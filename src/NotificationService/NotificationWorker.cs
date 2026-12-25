namespace Pitstop.NotificationService;

public class NotificationWorker : IHostedService, IMessageHandlerCallback
{
    private readonly IMessageHandler _messageHandler;
    private readonly INotificationRepository _repo;
    private readonly IEmailNotifier _emailNotifier;
    private readonly TimeProvider _timeProvider;

    public NotificationWorker(IMessageHandler messageHandler, INotificationRepository repo, IEmailNotifier emailNotifier,
        TimeProvider timeProvider)
    {
        _messageHandler = messageHandler;
        _repo = repo;
        _emailNotifier = emailNotifier;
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
                default:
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
        Customer customer = Customer.CreateFrom(cr);

        Log.Information("Register customer: {Id}, {Name}, {TelephoneNumber}, {Email}",
            customer.CustomerId, customer.Name, customer.TelephoneNumber, customer.EmailAddress);

        await _repo.RegisterCustomerAsync(customer);
    }

    private async Task HandleAsync(MaintenanceJobPlanned mjp)
    {
        MaintenanceJob job = MaintenanceJob.CreateFrom(mjp);

        Log.Information("Register Maintenance Job: {Id}, {CustomerId}, {VehicleLicenseNumber}, {StartTime}, {Description}",
            job.JobId, job.CustomerId, job.LicenseNumber, job.StartTime, job.Description);

        await _repo.RegisterMaintenanceJobAsync(job);
    }

    private async Task HandleAsync(MaintenanceJobFinished mjf)
    {
        Log.Information("Remove finished Maintenance Job: {Id}", mjf.JobId);

        await _repo.RemoveMaintenanceJobsAsync(new string[] { mjf.JobId.ToString() });
    }

    private async Task HandleAsync(DayHasPassed dhp)
    {
        // The date from the event, so all consumers agree on "today", also when the message is processed late
        // (e.g. after a restart, or a replay from the dead-letter queue).
        DateTime today = dhp.Date?.ToDateTime(TimeOnly.MinValue) ?? _timeProvider.GetLocalNow().Date;

        IEnumerable<MaintenanceJob> jobsToNotify = await _repo.GetMaintenanceJobsForTodayAsync(today);
        foreach (var jobsPerCustomer in jobsToNotify.GroupBy(job => job.CustomerId))
        {
            // A problem with one customer must not stop the reminders for the others. The error is logged and
            // the message is still acknowledged (not dead-lettered, see ADR-0011). The reminder isn't retried:
            // the next DayHasPassed only selects the jobs of that day, and a reminder for an appointment that
            // has already passed is of no use.
            try
            {
                await NotifyCustomerAsync(jobsPerCustomer.Key, jobsPerCustomer.ToList());
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error while notifying customer {CustomerId}. The maintenance reminder is not sent " +
                    "and not retried. Continuing with the next customer.",
                    jobsPerCustomer.Key);
            }
        }
    }

    private async Task NotifyCustomerAsync(string customerId, IReadOnlyList<MaintenanceJob> jobs)
    {
        Customer customer = await _repo.GetCustomerAsync(customerId);
        if (customer == null)
        {
            Log.Warning("Customer {CustomerId} not found; no maintenance reminder sent.", customerId);
            return;
        }
        if (string.IsNullOrWhiteSpace(customer.EmailAddress))
        {
            Log.Warning("Customer {CustomerId} has no email address; no maintenance reminder sent.", customerId);
            return;
        }

        // build notification body
        StringBuilder body = new StringBuilder();
        body.AppendLine($"Dear {customer.Name},\n");
        body.AppendLine($"We would like to remind you that you have an appointment with us for maintenance on your vehicle(s):\n");
        foreach (MaintenanceJob job in jobs)
        {
            body.AppendLine($"- {job.StartTime.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)} at {job.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture)} : " +
                $"{job.Description} on vehicle with license-number {job.LicenseNumber}");
        }

        body.AppendLine($"\nPlease make sure you're present at least 10 minutes before the (first) job is planned.");
        body.AppendLine($"Once arrived, you can notify your arrival at our front-desk.\n");
        body.AppendLine($"Greetings,\n");
        body.AppendLine($"The PitStop crew");

        // send notification
        await _emailNotifier.SendEmailAsync(
            customer.EmailAddress, "noreply@pitstop.nl", "Vehicle maintenance reminder", body.ToString());
        Log.Information("Sent notification to: {CustomerName}", customer.Name);

        // remove jobs for which a notification was sent
        await _repo.RemoveMaintenanceJobsAsync(jobs.Select(job => job.JobId));
    }
}