namespace Pitstop.NotificationService.UnitTests.NotificationWorkerTests;

/// <summary>
/// The NotificationService takes "today" from the DayHasPassed event, so a late message notifies for the right day.
/// </summary>
[TestClass]
public class DayHasPassedDateTests
{
    [TestMethod]
    public async Task DayHasPassed_With_A_Date_Should_Notify_For_That_Date()
    {
        // arrange: the JSON as the TimeService publishes it
        string json = MessageSerializer.Serialize(new DayHasPassedEventBuilder().WithDate(new DateOnly(2026, 12, 25)).Build());
        StringAssert.Contains(json, "\"Date\":\"2026-12-25\"");

        // act
        DateTime requestedDate = await HandleAndGetRequestedDateAsync(json);

        // assert
        Assert.AreEqual(new DateTime(2026, 12, 25), requestedDate);
    }

    [TestMethod]
    public async Task DayHasPassed_Without_A_Date_Should_Notify_For_Today()
    {
        // arrange: a message from before the date was added
        string json = $"{{\"MessageId\":\"{Guid.NewGuid()}\",\"MessageType\":\"DayHasPassed\"}}";
        var timeProvider = new FakeTimeProvider(new DateTime(2026, 12, 24, 0, 1, 0));

        // act
        DateTime requestedDate = await HandleAndGetRequestedDateAsync(json, timeProvider);

        // assert: "today" comes from the time provider
        Assert.AreEqual(new DateTime(2026, 12, 24), requestedDate);
    }

    private static async Task<DateTime> HandleAndGetRequestedDateAsync(string json, TimeProvider timeProvider = null)
    {
        DateTime requestedDate = default;
        var repoMock = new Mock<INotificationRepository>();
        repoMock
            .Setup(r => r.GetMaintenanceJobsForTodayAsync(It.IsAny<DateTime>()))
            .Callback<DateTime>(date => requestedDate = date)
            .ReturnsAsync(Enumerable.Empty<MaintenanceJob>());
        var sut = new NotificationWorker(new Mock<IMessageHandler>().Object, repoMock.Object,
            new Mock<IEmailNotifier>().Object, timeProvider ?? TimeProvider.System);

        bool handled = await sut.HandleMessageAsync("DayHasPassed", json);

        Assert.IsTrue(handled);
        return requestedDate;
    }
}
