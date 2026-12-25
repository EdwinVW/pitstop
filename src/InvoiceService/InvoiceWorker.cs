namespace Pitstop.InvoiceService;

public class InvoiceWorker : IHostedService, IMessageHandlerCallback
{
    private const decimal HOURLY_RATE = 18.50M;
    private readonly IMessageHandler _messageHandler;
    private readonly IInvoiceRepository _repo;
    private readonly IEmailCommunicator _emailCommunicator;
    private readonly TimeProvider _timeProvider;

    public InvoiceWorker(IMessageHandler messageHandler, IInvoiceRepository repo, IEmailCommunicator emailCommunicator,
        TimeProvider timeProvider)
    {
        _messageHandler = messageHandler;
        _repo = repo;
        _emailCommunicator = emailCommunicator;
        _timeProvider = timeProvider;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return _messageHandler.StartAsync(this, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return _messageHandler.StopAsync(cancellationToken);
    }

    public async Task<bool> HandleMessageAsync(string messageType, string message)
    {
        try
        {
            JsonNode messageNode = MessageSerializer.Deserialize(message);
            switch (messageType)
            {
                case "CustomerRegistered":
                    await HandleAsync(MessageSerializer.Deserialize<CustomerRegistered>(messageNode));
                    break;
                case "MaintenanceJobPlanned":
                    await HandleAsync(MessageSerializer.Deserialize<MaintenanceJobPlanned>(messageNode));
                    break;
                case "MaintenanceJobFinished":
                    await HandleAsync(MessageSerializer.Deserialize<MaintenanceJobFinished>(messageNode));
                    break;
                case "DayHasPassed":
                    await HandleAsync(MessageSerializer.Deserialize<DayHasPassed>(messageNode));
                    break;
            }
        }
        catch (Exception ex)
        {
            // Returning false makes the message-handler move the message to the dead-letter queue,
            // so it isn't lost and can be replayed once the cause has been fixed.
            Log.Error(ex, "Error while handling {MessageType} event.", messageType);
            return false;
        }

        // Message types this service isn't interested in are acknowledged too (the exchange is a fanout).
        return true;
    }

    private async Task HandleAsync(CustomerRegistered cr)
    {
        Log.Information("Register customer: {Id}, {Name}, {Address}, {PostalCode}, {City}",
            cr.CustomerId, cr.Name, cr.Address, cr.PostalCode, cr.City);

        Customer customer = Customer.CreateFrom(cr);

        await _repo.RegisterCustomerAsync(customer);
    }

    private async Task HandleAsync(MaintenanceJobPlanned mjp)
    {
        Log.Information("Register Maintenance Job: {Id}, {Description}, {CustomerId}, {VehicleLicenseNumber}",
            mjp.JobId, mjp.Description, mjp.CustomerInfo.Id, mjp.VehicleInfo.LicenseNumber);

        MaintenanceJob job = MaintenanceJob.CreateFrom(mjp);

        await _repo.RegisterMaintenanceJobAsync(job);
    }

    private async Task HandleAsync(MaintenanceJobFinished mjf)
    {
        Log.Information("Finish Maintenance Job: {Id}, {StartTime}, {EndTime}",
            mjf.JobId, mjf.StartTime, mjf.EndTime);

        await _repo.MarkMaintenanceJobAsFinished(mjf.JobId, mjf.StartTime, mjf.EndTime);
    }

    private async Task HandleAsync(DayHasPassed dhp)
    {
        // First retry invoices that were registered earlier but whose mail failed.
        await SendUnsentInvoicesAsync();

        var jobs = await _repo.GetMaintenanceJobsToBeInvoicedAsync();
        foreach (var jobsPerCustomer in jobs.GroupBy(job => job.CustomerId))
        {
            // A problem with one customer must not stop the invoicing of the others. The error is logged and
            // the message is still acknowledged (not dead-lettered, see ADR-0011): the database state drives
            // the retry. Jobs that weren't invoiced keep InvoiceSent = 0, and an invoice that was registered
            // but not mailed keeps Sent = 0; both are picked up again on the next DayHasPassed.
            try
            {
                await InvoiceCustomerAsync(jobsPerCustomer.Key, jobsPerCustomer);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error while invoicing customer {CustomerId}. The jobs or the unsent invoice are " +
                    "retried on the next DayHasPassed. Continuing with the next customer.",
                    jobsPerCustomer.Key);
            }
        }
    }

    private async Task InvoiceCustomerAsync(string customerId, IEnumerable<MaintenanceJob> jobs)
    {
        Customer customer = await _repo.GetCustomerAsync(customerId);
        if (customer == null)
        {
            Log.Warning("Customer {CustomerId} not found; jobs not invoiced. They are retried on the next day.",
                customerId);
            return;
        }

        Invoice invoice = CreateInvoice(customer, jobs, _timeProvider.GetLocalNow().DateTime);

        // Register first, then send: the invoice is stored and its jobs are marked in one transaction,
        // so a failed send can't lead to a second invoice for the same jobs. The mail is retried
        // (SendUnsentInvoicesAsync) until it has been sent.
        await _repo.RegisterInvoiceAsync(invoice);
        await SendAndMarkAsSentAsync(customer, invoice);
    }

    private async Task SendUnsentInvoicesAsync()
    {
        foreach (Invoice invoice in await _repo.GetUnsentInvoicesAsync())
        {
            try
            {
                Customer customer = await _repo.GetCustomerAsync(invoice.CustomerId);
                if (customer == null)
                {
                    Log.Warning("Customer {CustomerId} of unsent invoice {InvoiceId} not found; invoice not sent.",
                        invoice.CustomerId, invoice.InvoiceId);
                    continue;
                }
                await SendAndMarkAsSentAsync(customer, invoice);
            }
            catch (Exception ex)
            {
                // Not dead-lettered (see ADR-0011): the invoice keeps Sent = 0, which drives the retry.
                Log.Error(ex, "Error while resending invoice {InvoiceId}. The invoice stays unsent and is " +
                    "retried on the next DayHasPassed. Continuing with the next invoice.",
                    invoice.InvoiceId);
            }
        }
    }

    private async Task SendAndMarkAsSentAsync(Customer customer, Invoice invoice)
    {
        await SendInvoice(customer, invoice);
        await _repo.MarkInvoiceAsSentAsync(invoice.InvoiceId);
        Log.Information("Invoice {Id} sent to {Customer}", invoice.InvoiceId, customer.Name);
    }

    private static Invoice CreateInvoice(Customer customer, IEnumerable<MaintenanceJob> jobs, DateTime invoiceDate)
    {
        Invoice invoice = new Invoice
        {
            InvoiceId = CreateInvoiceId(invoiceDate),
            InvoiceDate = invoiceDate.Date,
            CustomerId = customer.CustomerId,
            JobIds = string.Join('|', jobs.Select(j => j.JobId))
        };

        // The specification is plain text (one line per job); it's HTML-encoded when the mail is built.
        StringBuilder specification = new StringBuilder();
        decimal totalAmount = 0;
        foreach (var job in jobs)
        {
            TimeSpan duration = job.EndTime.Value.Subtract(job.StartTime.Value);
            decimal amount = Math.Round((decimal)duration.TotalHours * HOURLY_RATE, 2);
            totalAmount += amount;
            specification.AppendLine(
                $"{job.EndTime.Value.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)} : {job.Description} " +
                $"on vehicle with license {job.LicenseNumber} - " +
                $"Duration: {duration.TotalHours.ToString("0.##", CultureInfo.InvariantCulture)} hour - " +
                $"Amount: € {FormatAmount(amount)}");
        }
        invoice.Specification = specification.ToString();
        invoice.Amount = totalAmount;
        return invoice;
    }

    /// <summary>
    /// Create a unique, readable invoice id: date and time (24-hour clock) plus a random part.
    /// </summary>
    /// <remarks>
    /// The random part makes ids unique when several invoices are created within the same second.
    /// </remarks>
    internal static string CreateInvoiceId(DateTime invoiceDate)
    {
        string randomPart = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
        return $"{invoiceDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}-{randomPart}";
    }

    private static string FormatAmount(decimal amount)
    {
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private async Task SendInvoice(Customer customer, Invoice invoice)
    {
        using MailMessage mailMessage = new MailMessage
        {
            From = new MailAddress("invoicing@pitstop.nl"),
            Subject = $"Pitstop Garage Invoice #{invoice.InvoiceId}",
            Body = CreateInvoiceHtml(customer, invoice),
            IsBodyHtml = true
        };
        mailMessage.To.Add("pitstop@prestoprint.nl");

        // Disposing the MailMessage also disposes the attachment, which releases the file handle on the banner.
        Attachment bannerImage = new Attachment(@"Assets/banner.jpg");
        bannerImage.ContentId = "banner.jpg";
        bannerImage.ContentDisposition.Inline = true;
        bannerImage.ContentDisposition.DispositionType = DispositionTypeNames.Inline;
        mailMessage.Attachments.Add(bannerImage);

        await _emailCommunicator.SendEmailAsync(mailMessage);
    }

    /// <summary>
    /// Build the HTML body of the invoice mail. All customer and job data is HTML-encoded.
    /// </summary>
    internal static string CreateInvoiceHtml(Customer customer, Invoice invoice)
    {
        static string Encode(string value) => WebUtility.HtmlEncode(value);

        StringBuilder body = new StringBuilder();

        // top banner
        body.AppendLine("<html><body style='width: 1150px; font-family: Arial;'>");
        body.AppendLine("<img src='cid:banner.jpg' alt='Pitstop Garage'>");

        body.AppendLine("<table style='width: 100%; border: 0px; font-size: 25pt;'><tr>");
        body.AppendLine("<td>PITSTOP GARAGE</td>");
        body.AppendLine("<td style='text-align: right;'>INVOICE</td>");
        body.AppendLine("</tr></table>");

        body.AppendLine("<hr>");

        // invoice and customer details
        body.AppendLine("<table style='width: 100%; border: 0px;'><tr>");

        body.AppendLine("<td width='150px' valign='top'>");
        body.AppendLine("Invoice reference<br/>");
        body.AppendLine("Invoice date<br/>");
        body.AppendLine("Amount<br/>");
        body.AppendLine("Payment due by<br/>");
        body.AppendLine("</td>");

        body.AppendLine("<td valign='top'>");
        body.AppendLine($": {Encode(invoice.InvoiceId)}<br/>");
        body.AppendLine($": {invoice.InvoiceDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}<br/>");
        body.AppendLine($": &euro; {FormatAmount(invoice.Amount)}<br/>");
        body.AppendLine($": {invoice.InvoiceDate.AddDays(30).ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}<br/>");
        body.AppendLine("</td>");

        body.AppendLine("<td width='50px' valign='top'>");
        body.AppendLine("To:");
        body.AppendLine("</td>");

        body.AppendLine("<td valign='top'>");
        body.AppendLine($"{Encode(customer.Name)}<br/>");
        body.AppendLine($"{Encode(customer.Address)}<br/>");
        body.AppendLine($"{Encode(customer.PostalCode)}<br/>");
        body.AppendLine($"{Encode(customer.City)}<br/>");
        body.AppendLine("</td>");

        body.AppendLine("</tr></table>");

        body.AppendLine("<hr><br/>");

        // body
        body.AppendLine($"Dear {Encode(customer.Name)},<br/><br/>");
        body.AppendLine("Hereby we send you an invoice for maintenance we executed on your vehicle(s):<br/>");

        body.AppendLine("<ol>");
        foreach (string specificationLine in invoice.Specification.Split('\n'))
        {
            string line = specificationLine.TrimEnd('\r');
            if (line.Length > 0)
            {
                body.AppendLine($"<li>{Encode(line)}</li>");
            }
        }
        body.AppendLine("</ol>");

        body.AppendLine($"Total amount : &euro; {FormatAmount(invoice.Amount)}<br/><br/>");

        body.AppendLine("Payment terms : Payment within 30 days of invoice date.<br/><br/>");

        // payment details
        body.AppendLine("Payment details<br/><br/>");

        body.AppendLine("<table style='width: 100%; border: 0px;'><tr>");

        body.AppendLine("<td width='120px' valign='top'>");
        body.AppendLine("Bank<br/>");
        body.AppendLine("Name<br/>");
        body.AppendLine("IBAN<br/>");
        body.AppendLine("Reference<br/>");
        body.AppendLine("</td>");

        body.AppendLine("<td valign='top'>");
        body.AppendLine(": ING<br/>");
        body.AppendLine(": Pitstop Garage<br/>");
        body.AppendLine(": NL20INGB0001234567<br/>");
        body.AppendLine($": {Encode(invoice.InvoiceId)}<br/>");
        body.AppendLine("</td>");

        body.AppendLine("</tr></table><br/>");

        // greetings
        body.AppendLine("Greetings,<br/><br/>");
        body.AppendLine("The PitStop crew<br/>");

        body.AppendLine("</body></html>");

        return body.ToString();
    }
}
