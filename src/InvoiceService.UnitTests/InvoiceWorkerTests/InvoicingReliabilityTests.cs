namespace Pitstop.InvoiceService.UnitTests.InvoiceWorkerTests;

/// <summary>
/// DayHasPassed invoicing: register before send, resend of unsent invoices, and isolation between customers.
/// </summary>
[TestClass]
public class InvoicingReliabilityTests
{
    private string _dayHasPassedJson;
    private Mock<IInvoiceRepository> _repoMock;
    private Mock<IEmailCommunicator> _emailMock;
    private InvoiceWorker _sut;

    [TestInitialize]
    public void Initialize()
    {
        _dayHasPassedJson = MessageSerializer.Serialize(new DayHasPassedEventBuilder().Build());
        _repoMock = new Mock<IInvoiceRepository>();
        _emailMock = new Mock<IEmailCommunicator>();
        _sut = new InvoiceWorker(new Mock<IMessageHandler>().Object, _repoMock.Object, _emailMock.Object, TimeProvider.System);

        _repoMock.Setup(r => r.GetUnsentInvoicesAsync()).ReturnsAsync(Enumerable.Empty<Invoice>());
        _repoMock.Setup(r => r.GetMaintenanceJobsToBeInvoicedAsync()).ReturnsAsync(Enumerable.Empty<MaintenanceJob>());
    }

    [TestMethod]
    public async Task Invoice_Should_Be_Registered_Before_It_Is_Sent_And_Marked_As_Sent_After()
    {
        // arrange
        Customer customer = new CustomerBuilder().Build();
        SetupJobs(CreateJob(customer));
        SetupCustomers(customer);

        var calls = new List<string>();
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>()))
            .Callback(() => calls.Add("register")).Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>()))
            .Callback(() => calls.Add("send")).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>()))
            .Callback(() => calls.Add("mark-sent")).Returns(Task.CompletedTask);

        // act
        bool result = await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        Assert.IsTrue(result);
        CollectionAssert.AreEqual(new[] { "register", "send", "mark-sent" }, calls);
    }

    [TestMethod]
    public async Task Invoice_Whose_Mail_Fails_Should_Stay_Unsent()
    {
        // arrange
        Customer customer = new CustomerBuilder().Build();
        SetupJobs(CreateJob(customer));
        SetupCustomers(customer);
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>())).Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>()))
            .ThrowsAsync(new SmtpException("SMTP server unavailable"));

        // act
        await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        _repoMock.Verify(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>()), Times.Once);
        _repoMock.Verify(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public async Task Unsent_Invoices_Should_Be_Resent_And_Marked_As_Sent()
    {
        // arrange
        Customer customer = new CustomerBuilder().Build();
        Invoice unsentInvoice = CreateInvoice("20261221080000-ABCDEF12", customer.CustomerId);
        _repoMock.Setup(r => r.GetUnsentInvoicesAsync()).ReturnsAsync(new[] { unsentInvoice });
        SetupCustomers(customer);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>())).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.MarkInvoiceAsSentAsync(unsentInvoice.InvoiceId)).Returns(Task.CompletedTask);

        // act
        await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        _emailMock.Verify(e => e.SendEmailAsync(It.Is<MailMessage>(m => m.Subject.Contains(unsentInvoice.InvoiceId))),
            Times.Once);
        _repoMock.Verify(r => r.MarkInvoiceAsSentAsync(unsentInvoice.InvoiceId), Times.Once);
        _repoMock.Verify(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>()), Times.Never);
    }

    [TestMethod]
    public async Task Missing_Customer_Should_Not_Stop_Invoicing_Of_Other_Customers()
    {
        // arrange
        Customer existingCustomer = new CustomerBuilder().Build();
        MaintenanceJob jobOfMissingCustomer = new MaintenanceJobBuilder().Build(); // customer unknown to the repo
        SetupJobs(jobOfMissingCustomer, CreateJob(existingCustomer));
        SetupCustomers(existingCustomer);
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>())).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>())).Returns(Task.CompletedTask);

        // act
        bool result = await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        Assert.IsTrue(result);
        _repoMock.Verify(r => r.RegisterInvoiceAsync(It.Is<Invoice>(i => i.CustomerId == existingCustomer.CustomerId)),
            Times.Once);
        _repoMock.Verify(r => r.RegisterInvoiceAsync(It.Is<Invoice>(i => i.CustomerId == jobOfMissingCustomer.CustomerId)),
            Times.Never);
    }

    [TestMethod]
    public async Task Failure_For_One_Customer_Should_Not_Stop_Invoicing_Of_Other_Customers()
    {
        // arrange
        Customer failingCustomer = new CustomerBuilder().Build();
        Customer otherCustomer = new CustomerBuilder().Build();
        SetupJobs(CreateJob(failingCustomer), CreateJob(otherCustomer));
        SetupCustomers(failingCustomer, otherCustomer);
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.Is<Invoice>(i => i.CustomerId == failingCustomer.CustomerId)))
            .ThrowsAsync(new InvalidOperationException("Database error"));
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.Is<Invoice>(i => i.CustomerId == otherCustomer.CustomerId)))
            .Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>())).Returns(Task.CompletedTask);

        // act
        await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        _emailMock.Verify(e => e.SendEmailAsync(It.IsAny<MailMessage>()), Times.Once);
        _repoMock.Verify(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task Invoice_Date_And_Id_Should_Come_From_The_TimeProvider()
    {
        // arrange
        var sut = new InvoiceWorker(new Mock<IMessageHandler>().Object, _repoMock.Object, _emailMock.Object,
            new FakeTimeProvider(new DateTime(2026, 12, 24, 15, 30, 0)));
        Customer customer = new CustomerBuilder().Build();
        SetupJobs(CreateJob(customer));
        SetupCustomers(customer);
        Invoice registered = null;
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>()))
            .Callback<Invoice>(i => registered = i)
            .Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>())).Returns(Task.CompletedTask);

        // act
        await sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        Assert.IsNotNull(registered);
        Assert.AreEqual(new DateTime(2026, 12, 24), registered.InvoiceDate);
        StringAssert.StartsWith(registered.InvoiceId, "20261224153000-");
    }

    [TestMethod]
    public void CreateInvoiceHtml_Should_Encode_Customer_And_Job_Data()
    {
        // arrange
        Customer customer = new CustomerBuilder()
            .WithName("<script>alert('x')</script>")
            .WithAddress("Main street 1 & 2")
            .Build();
        Invoice invoice = CreateInvoice("20261221080000-ABCDEF12", customer.CustomerId);
        invoice.Specification = "21-12-2026 : <b>Brakes</b> on vehicle with license AB-12-CD\n";

        // act
        string html = InvoiceWorker.CreateInvoiceHtml(customer, invoice);

        // assert
        StringAssert.DoesNotMatch(html, new System.Text.RegularExpressions.Regex("<script>|<b>"));
        StringAssert.Contains(html, "&lt;script&gt;");
        StringAssert.Contains(html, "Main street 1 &amp; 2");
        StringAssert.Contains(html, "&lt;b&gt;Brakes&lt;/b&gt;");
        StringAssert.StartsWith(html, "<html><body");
        StringAssert.Contains(html, "<img src='cid:banner.jpg'");
        StringAssert.EndsWith(html.TrimEnd(), "</body></html>");
    }

    [TestMethod]
    public void CreateInvoiceId_Should_Use_24_Hour_Clock_And_Be_Unique()
    {
        // arrange
        DateTime afternoon = new DateTime(2026, 12, 21, 13, 5, 9);

        // act
        string id1 = InvoiceWorker.CreateInvoiceId(afternoon);
        string id2 = InvoiceWorker.CreateInvoiceId(afternoon);

        // assert
        StringAssert.StartsWith(id1, "20261221130509-");
        Assert.AreNotEqual(id1, id2);
    }

    [TestMethod]
    public async Task Specification_Should_Format_Duration_With_At_Most_Two_Decimals()
    {
        // arrange
        Customer customer = new CustomerBuilder().Build();
        MaintenanceJob job = new MaintenanceJobBuilder()
            .WithCustomerId(customer.CustomerId)
            .WithStartTime(DateTime.Today.AddHours(8))
            .WithEndTime(DateTime.Today.AddHours(8).AddMinutes(95)) // 1.58333... hours
            .Build();
        SetupJobs(job);
        SetupCustomers(customer);
        Invoice registeredInvoice = null;
        _repoMock.Setup(r => r.RegisterInvoiceAsync(It.IsAny<Invoice>()))
            .Callback<Invoice>(i => registeredInvoice = i).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.MarkInvoiceAsSentAsync(It.IsAny<string>())).Returns(Task.CompletedTask);
        _emailMock.Setup(e => e.SendEmailAsync(It.IsAny<MailMessage>())).Returns(Task.CompletedTask);

        // act
        await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        StringAssert.Contains(registeredInvoice.Specification, "Duration: 1.58 hour");
    }

    private void SetupJobs(params MaintenanceJob[] jobs)
    {
        _repoMock.Setup(r => r.GetMaintenanceJobsToBeInvoicedAsync()).ReturnsAsync(jobs);
    }

    private void SetupCustomers(params Customer[] customers)
    {
        foreach (Customer customer in customers)
        {
            _repoMock.Setup(r => r.GetCustomerAsync(customer.CustomerId)).ReturnsAsync(customer);
        }
    }

    private static MaintenanceJob CreateJob(Customer customer)
    {
        return new MaintenanceJobBuilder()
            .WithCustomerId(customer.CustomerId)
            .WithStartTime(DateTime.Today.AddHours(8))
            .WithEndTime(DateTime.Today.AddHours(10))
            .Build();
    }

    private static Invoice CreateInvoice(string invoiceId, string customerId)
    {
        return new Invoice
        {
            InvoiceId = invoiceId,
            InvoiceDate = DateTime.Today,
            CustomerId = customerId,
            Amount = 37.00M,
            Specification = "Some job\n",
            JobIds = Guid.NewGuid().ToString()
        };
    }
}
