namespace Pitstop.Infrastructure.Messaging.UnitTests;

[TestClass]
public class RabbitMQMessageHandlerTests
{
    private const ulong DELIVERY_TAG = 42;
    private const string MESSAGE_TYPE = "CustomerRegistered";
    private const string BODY = "{ \"CustomerId\": \"1\" }";

    [TestMethod]
    public async Task HandleDelivery_Should_Pass_MessageType_And_Body_To_Callback()
    {
        // arrange
        var channelMock = new Mock<IChannel>();
        var callbackMock = new Mock<IMessageHandlerCallback>();
        callbackMock.Setup(c => c.HandleMessageAsync(MESSAGE_TYPE, BODY)).ReturnsAsync(true);

        // act
        await HandleDeliveryAsync(channelMock, callbackMock, CreateProperties(MESSAGE_TYPE));

        // assert
        callbackMock.VerifyAll();
    }

    [TestMethod]
    public async Task HandleDelivery_When_Callback_Returns_True_Should_Ack()
    {
        // arrange
        var channelMock = new Mock<IChannel>();
        var callbackMock = new Mock<IMessageHandlerCallback>();
        callbackMock.Setup(c => c.HandleMessageAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);

        // act
        await HandleDeliveryAsync(channelMock, callbackMock, CreateProperties(MESSAGE_TYPE));

        // assert
        channelMock.Verify(c => c.BasicAckAsync(DELIVERY_TAG, false, It.IsAny<CancellationToken>()), Times.Once);
        channelMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task HandleDelivery_When_Callback_Returns_False_Should_Nack_Without_Requeue()
    {
        // arrange
        var channelMock = new Mock<IChannel>();
        var callbackMock = new Mock<IMessageHandlerCallback>();
        callbackMock.Setup(c => c.HandleMessageAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(false);

        // act
        await HandleDeliveryAsync(channelMock, callbackMock, CreateProperties(MESSAGE_TYPE));

        // assert
        VerifyNackedWithoutRequeue(channelMock);
    }

    [TestMethod]
    public async Task HandleDelivery_When_Callback_Throws_Should_Nack_Without_Requeue()
    {
        // arrange
        var channelMock = new Mock<IChannel>();
        var callbackMock = new Mock<IMessageHandlerCallback>();
        callbackMock
            .Setup(c => c.HandleMessageAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new IOException("Disk full"));

        // act
        await HandleDeliveryAsync(channelMock, callbackMock, CreateProperties(MESSAGE_TYPE));

        // assert
        VerifyNackedWithoutRequeue(channelMock);
    }

    [TestMethod]
    public async Task HandleDelivery_Without_MessageType_Header_Should_Nack_Without_Calling_Callback()
    {
        // arrange
        var channelMock = new Mock<IChannel>();
        var callbackMock = new Mock<IMessageHandlerCallback>();
        var properties = new BasicProperties { Headers = new Dictionary<string, object>() };

        // act
        await HandleDeliveryAsync(channelMock, callbackMock, properties);

        // assert
        VerifyNackedWithoutRequeue(channelMock);
        callbackMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task HandleDelivery_Without_Headers_Should_Nack_Without_Calling_Callback()
    {
        // arrange
        var channelMock = new Mock<IChannel>();
        var callbackMock = new Mock<IMessageHandlerCallback>();

        // act
        await HandleDeliveryAsync(channelMock, callbackMock, new BasicProperties());

        // assert
        VerifyNackedWithoutRequeue(channelMock);
        callbackMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public async Task DeclareTopology_Should_Declare_DeadLetter_Exchange_And_Queue()
    {
        // arrange
        var channelMock = new Mock<IChannel>();

        // act
        await RabbitMQMessageHandler.DeclareTopologyAsync(channelMock.Object, "Pitstop", "Invoicing", "", 10,
            CancellationToken.None);

        // assert
        channelMock.Verify(c => c.ExchangeDeclareAsync("Invoicing.dlx", ExchangeType.Fanout, true, false,
            It.IsAny<IDictionary<string, object>>(), false, false, It.IsAny<CancellationToken>()), Times.Once);
        channelMock.Verify(c => c.QueueDeclareAsync("Invoicing.dlq", true, false, false,
            It.IsAny<IDictionary<string, object>>(), false, false, It.IsAny<CancellationToken>()), Times.Once);
        channelMock.Verify(c => c.QueueBindAsync("Invoicing.dlq", "Invoicing.dlx", "",
            It.IsAny<IDictionary<string, object>>(), false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task DeclareTopology_Should_Declare_Queue_With_DeadLetter_Exchange_Argument()
    {
        // arrange
        var channelMock = new Mock<IChannel>();

        // act
        await RabbitMQMessageHandler.DeclareTopologyAsync(channelMock.Object, "Pitstop", "Invoicing", "invoices", 10,
            CancellationToken.None);

        // assert
        channelMock.Verify(c => c.ExchangeDeclareAsync("Pitstop", ExchangeType.Fanout, true, false,
            It.IsAny<IDictionary<string, object>>(), false, false, It.IsAny<CancellationToken>()), Times.Once);
        channelMock.Verify(c => c.QueueDeclareAsync("Invoicing", true, false, false,
            It.Is<IDictionary<string, object>>(args => (string)args["x-dead-letter-exchange"] == "Invoicing.dlx"),
            false, false, It.IsAny<CancellationToken>()), Times.Once);
        channelMock.Verify(c => c.QueueBindAsync("Invoicing", "Pitstop", "invoices",
            It.IsAny<IDictionary<string, object>>(), false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestMethod]
    public async Task DeclareTopology_Should_Set_Prefetch_Count()
    {
        // arrange
        var channelMock = new Mock<IChannel>();

        // act
        await RabbitMQMessageHandler.DeclareTopologyAsync(channelMock.Object, "Pitstop", "Invoicing", "", 25,
            CancellationToken.None);

        // assert
        channelMock.Verify(c => c.BasicQosAsync(0, 25, false, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Task HandleDeliveryAsync(Mock<IChannel> channelMock, Mock<IMessageHandlerCallback> callbackMock,
        IReadOnlyBasicProperties properties)
    {
        return RabbitMQMessageHandler.HandleDeliveryAsync(channelMock.Object, callbackMock.Object, DELIVERY_TAG,
            properties, Encoding.UTF8.GetBytes(BODY), CancellationToken.None);
    }

    /// <summary>
    /// Header values arrive from the broker as UTF-8 bytes, so the tests use bytes too.
    /// </summary>
    private static BasicProperties CreateProperties(string messageType)
    {
        return new BasicProperties
        {
            Headers = new Dictionary<string, object> { { "MessageType", Encoding.UTF8.GetBytes(messageType) } }
        };
    }

    private static void VerifyNackedWithoutRequeue(Mock<IChannel> channelMock)
    {
        channelMock.Verify(c => c.BasicNackAsync(DELIVERY_TAG, false, false, It.IsAny<CancellationToken>()),
            Times.Once);
        channelMock.VerifyNoOtherCalls();
    }
}
