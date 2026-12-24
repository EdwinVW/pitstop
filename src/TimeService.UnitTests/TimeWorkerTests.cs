namespace Pitstop.TimeService.UnitTests;

[TestClass]
public class TimeWorkerTests
{
    private Mock<IMessagePublisher> _publisherMock;

    [TestInitialize]
    public void Initialize()
    {
        _publisherMock = new Mock<IMessagePublisher>();
        _publisherMock
            .Setup(p => p.PublishMessageAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [TestMethod]
    public async Task Check_On_The_Same_Day_Should_Not_Publish()
    {
        // arrange
        var timeProvider = new FakeTimeProvider(new DateTime(2026, 12, 21, 8, 0, 0));
        var sut = new TimeWorker(_publisherMock.Object, timeProvider);
        timeProvider.Advance(TimeSpan.FromHours(15)); // 23:00, same day

        // act
        await sut.CheckForDayChangeAsync();

        // assert
        _publisherMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task Check_After_Midnight_Should_Publish_DayHasPassed_Once()
    {
        // arrange
        var timeProvider = new FakeTimeProvider(new DateTime(2026, 12, 21, 23, 59, 0));
        var sut = new TimeWorker(_publisherMock.Object, timeProvider);
        timeProvider.Advance(TimeSpan.FromMinutes(2)); // 00:01 next day

        // act
        await sut.CheckForDayChangeAsync();
        await sut.CheckForDayChangeAsync(); // second check on the same (new) day

        // assert: the event carries the date that just started
        _publisherMock.Verify(p => p.PublishMessageAsync("DayHasPassed",
            It.Is<DayHasPassed>(e => e.Date == new DateOnly(2026, 12, 22)), ""), Times.Once);
    }

    [TestMethod]
    public async Task Check_On_Next_Day_Less_Than_24_Hours_After_Start_Should_Publish()
    {
        // arrange: a service that (re)started late in the day must still publish after midnight.
        var timeProvider = new FakeTimeProvider(new DateTime(2026, 12, 21, 22, 0, 0));
        var sut = new TimeWorker(_publisherMock.Object, timeProvider);
        timeProvider.Advance(TimeSpan.FromHours(3)); // 01:00 next day, only 3 hours after start

        // act
        await sut.CheckForDayChangeAsync();

        // assert
        _publisherMock.Verify(p => p.PublishMessageAsync("DayHasPassed", It.IsAny<object>(), ""), Times.Once);
    }

    [TestMethod]
    public async Task Failed_Publish_Should_Be_Retried_At_The_Next_Check()
    {
        // arrange
        var timeProvider = new FakeTimeProvider(new DateTime(2026, 12, 21, 23, 59, 0));
        var sut = new TimeWorker(_publisherMock.Object, timeProvider);
        timeProvider.Advance(TimeSpan.FromMinutes(2));
        _publisherMock
            .SetupSequence(p => p.PublishMessageAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("Broker unavailable"))
            .Returns(Task.CompletedTask);

        // act
        await sut.CheckForDayChangeAsync(); // fails, must not throw
        await sut.CheckForDayChangeAsync(); // retried and succeeds
        await sut.CheckForDayChangeAsync(); // already published for this day

        // assert
        _publisherMock.Verify(p => p.PublishMessageAsync("DayHasPassed", It.IsAny<object>(), ""), Times.Exactly(2));
    }
}
