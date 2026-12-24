namespace Pitstop.NotificationService.UnitTests.NotificationWorkerTests;

/// <summary>
/// The result of HandleMessageAsync decides what the message-handler does with the message:
/// true = acknowledge, false = move to the dead-letter queue.
/// </summary>
[TestClass]
public class HandleMessageResultTests
{
    [TestMethod]
    public async Task HandleMessage_That_Is_Handled_Should_Return_True()
    {
        // arrange
        string json = JsonConvert.SerializeObject(new CustomerRegisteredEventBuilder().Build());
        Mock<INotificationRepository> repoMock = new Mock<INotificationRepository>();
        repoMock
            .Setup(r => r.RegisterCustomerAsync(It.IsAny<Customer>()))
            .Returns(Task.CompletedTask);
        NotificationWorker sut = CreateSut(repoMock);

        // act
        bool result = await sut.HandleMessageAsync("CustomerRegistered", json);

        // assert
        Assert.IsTrue(result);
    }

    [TestMethod]
    public async Task HandleMessage_That_Fails_Should_Return_False()
    {
        // arrange
        string json = JsonConvert.SerializeObject(new CustomerRegisteredEventBuilder().Build());
        Mock<INotificationRepository> repoMock = new Mock<INotificationRepository>();
        repoMock
            .Setup(r => r.RegisterCustomerAsync(It.IsAny<Customer>()))
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));
        NotificationWorker sut = CreateSut(repoMock);

        // act
        bool result = await sut.HandleMessageAsync("CustomerRegistered", json);

        // assert
        Assert.IsFalse(result);
    }

    [TestMethod]
    public async Task HandleMessage_With_Invalid_Json_Should_Return_False()
    {
        // arrange
        Mock<INotificationRepository> repoMock = new Mock<INotificationRepository>();
        NotificationWorker sut = CreateSut(repoMock);

        // act
        bool result = await sut.HandleMessageAsync("CustomerRegistered", "{ this is not json");

        // assert
        Assert.IsFalse(result);
        repoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task HandleMessage_With_Unknown_MessageType_Should_Return_True()
    {
        // arrange
        Mock<INotificationRepository> repoMock = new Mock<INotificationRepository>();
        NotificationWorker sut = CreateSut(repoMock);

        // act
        bool result = await sut.HandleMessageAsync("SomethingElseHappened", "{}");

        // assert
        Assert.IsTrue(result);
        repoMock.VerifyNoOtherCalls();
    }

    private static NotificationWorker CreateSut(Mock<INotificationRepository> repoMock)
    {
        return new NotificationWorker(new Mock<IMessageHandler>().Object, repoMock.Object, new Mock<IEmailNotifier>().Object, TimeProvider.System);
    }
}
