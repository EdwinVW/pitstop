namespace Pitstop.NotificationService.UnitTests.NotificationWorkerTests;

/// <summary>
/// DayHasPassed reminders: a problem with one customer must not stop the reminders for the others.
/// </summary>
[TestClass]
public class NotificationBatchTests
{
    private string _dayHasPassedJson;
    private Mock<INotificationRepository> _repoMock;
    private Mock<IEmailNotifier> _emailMock;
    private NotificationWorker _sut;

    [TestInitialize]
    public void Initialize()
    {
        _dayHasPassedJson = MessageSerializer.Serialize(new DayHasPassedEventBuilder().Build());
        _repoMock = new Mock<INotificationRepository>();
        _emailMock = new Mock<IEmailNotifier>();
        _sut = new NotificationWorker(new Mock<IMessageHandler>().Object, _repoMock.Object, _emailMock.Object, TimeProvider.System);

        _repoMock.Setup(r => r.RemoveMaintenanceJobsAsync(It.IsAny<IEnumerable<string>>())).Returns(Task.CompletedTask);
        _emailMock
            .Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [TestMethod]
    public async Task Missing_Customer_Should_Not_Stop_Reminders_For_Other_Customers()
    {
        // arrange
        Customer existingCustomer = new CustomerBuilder().Build();
        MaintenanceJob jobOfMissingCustomer = new MaintenanceJobBuilder().Build(); // customer unknown to the repo
        SetupJobs(jobOfMissingCustomer, CreateJob(existingCustomer));
        SetupCustomers(existingCustomer);

        // act
        bool result = await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        Assert.IsTrue(result);
        VerifyReminderSentTo(existingCustomer, Times.Once());
        _emailMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Once);
        // The jobs of the missing customer are kept.
        _repoMock.Verify(r => r.RemoveMaintenanceJobsAsync(
            It.Is<IEnumerable<string>>(ids => ids.Contains(jobOfMissingCustomer.JobId))), Times.Never);
    }

    [TestMethod]
    public async Task Customer_Without_Email_Address_Should_Not_Stop_Reminders_For_Other_Customers()
    {
        // arrange
        Customer customerWithoutEmail = new CustomerBuilder().WithEmailAddress(null).Build();
        Customer otherCustomer = new CustomerBuilder().Build();
        SetupJobs(CreateJob(customerWithoutEmail), CreateJob(otherCustomer));
        SetupCustomers(customerWithoutEmail, otherCustomer);

        // act
        await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        VerifyReminderSentTo(otherCustomer, Times.Once());
        _emailMock.Verify(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public async Task Failing_Mail_For_One_Customer_Should_Not_Stop_Reminders_For_Other_Customers()
    {
        // arrange
        Customer failingCustomer = new CustomerBuilder().Build();
        Customer otherCustomer = new CustomerBuilder().Build();
        MaintenanceJob jobOfFailingCustomer = CreateJob(failingCustomer);
        SetupJobs(jobOfFailingCustomer, CreateJob(otherCustomer));
        SetupCustomers(failingCustomer, otherCustomer);
        _emailMock
            .Setup(e => e.SendEmailAsync(failingCustomer.EmailAddress, It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("SMTP server unavailable"));

        // act
        await _sut.HandleMessageAsync("DayHasPassed", _dayHasPassedJson);

        // assert
        VerifyReminderSentTo(otherCustomer, Times.Once());
        // The jobs of the customer whose mail failed are kept.
        _repoMock.Verify(r => r.RemoveMaintenanceJobsAsync(
            It.Is<IEnumerable<string>>(ids => ids.Contains(jobOfFailingCustomer.JobId))), Times.Never);
    }

    private void SetupJobs(params MaintenanceJob[] jobs)
    {
        _repoMock.Setup(r => r.GetMaintenanceJobsForTodayAsync(It.IsAny<DateTime>())).ReturnsAsync(jobs);
    }

    private void SetupCustomers(params Customer[] customers)
    {
        foreach (Customer customer in customers)
        {
            _repoMock.Setup(r => r.GetCustomerAsync(customer.CustomerId)).ReturnsAsync(customer);
        }
    }

    private void VerifyReminderSentTo(Customer customer, Times times)
    {
        _emailMock.Verify(e => e.SendEmailAsync(customer.EmailAddress, It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<string>()), times);
    }

    private static MaintenanceJob CreateJob(Customer customer)
    {
        return new MaintenanceJobBuilder()
            .WithCustomerId(customer.CustomerId)
            .WithStartTime(DateTime.Today.AddHours(8))
            .Build();
    }
}
