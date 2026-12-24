namespace Pitstop.InvoiceService.UnitTests.InvoiceWorkerTests;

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
        Mock<IInvoiceRepository> repoMock = new Mock<IInvoiceRepository>();
        repoMock
            .Setup(r => r.RegisterCustomerAsync(It.IsAny<Customer>()))
            .Returns(Task.CompletedTask);
        InvoiceWorker sut = CreateSut(repoMock);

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
        Mock<IInvoiceRepository> repoMock = new Mock<IInvoiceRepository>();
        repoMock
            .Setup(r => r.RegisterCustomerAsync(It.IsAny<Customer>()))
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));
        InvoiceWorker sut = CreateSut(repoMock);

        // act
        bool result = await sut.HandleMessageAsync("CustomerRegistered", json);

        // assert
        Assert.IsFalse(result);
    }

    [TestMethod]
    public async Task HandleMessage_With_Invalid_Json_Should_Return_False()
    {
        // arrange
        Mock<IInvoiceRepository> repoMock = new Mock<IInvoiceRepository>();
        InvoiceWorker sut = CreateSut(repoMock);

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
        Mock<IInvoiceRepository> repoMock = new Mock<IInvoiceRepository>();
        InvoiceWorker sut = CreateSut(repoMock);

        // act
        bool result = await sut.HandleMessageAsync("SomethingElseHappened", "{}");

        // assert
        Assert.IsTrue(result);
        repoMock.VerifyNoOtherCalls();
    }

    private static InvoiceWorker CreateSut(Mock<IInvoiceRepository> repoMock)
    {
        return new InvoiceWorker(new Mock<IMessageHandler>().Object, repoMock.Object, new Mock<IEmailCommunicator>().Object, TimeProvider.System);
    }
}
