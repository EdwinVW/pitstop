namespace Pitstop.Infrastructure.Messaging;

public class RabbitMQMessageHandler : IMessageHandler
{
    public const ushort DEFAULT_PREFETCH_COUNT = 10;
    private const int DEFAULT_PORT = 5672;
    private const string DEFAULT_VIRTUAL_HOST = "/";
    private const string MESSAGE_TYPE_HEADER = "MessageType";

    private readonly List<string> _hosts;
    private readonly string _username;
    private readonly string _virtualHost;
    private readonly string _password;
    private readonly string _exchange;
    private readonly string _queueName;
    private readonly string _routingKey;
    private readonly int _port;
    private readonly ushort _prefetchCount;
    private IConnection _connection;
    private IChannel _channel;
    private AsyncEventingBasicConsumer _consumer;
    private string _consumerTag;
    private IMessageHandlerCallback _callback;

    public RabbitMQMessageHandler(string host, string username, string password, 
        string exchange, string queueName, string routingKey)
        : this([host], DEFAULT_VIRTUAL_HOST, username, password, 
            exchange, queueName, routingKey, DEFAULT_PORT)
    {
    }

     public RabbitMQMessageHandler(string host, string virtualHost, string username, string password, 
        string exchange, string queueName, string routingKey)
        : this([host], virtualHost, username, password, 
            exchange, queueName, routingKey, DEFAULT_PORT)
    {
    }   

    public RabbitMQMessageHandler(string host, string username, string password, 
        string exchange, string queueName, string routingKey, int port)
        : this([host], DEFAULT_VIRTUAL_HOST, username, password, 
            exchange, queueName, routingKey, port)
    {
    }
    public RabbitMQMessageHandler(string host, string virtualHost, string username, string password, 
        string exchange, string queueName, string routingKey, int port)
        : this([host], virtualHost, username, password, 
            exchange, queueName, routingKey, port)
    {
    }    

    public RabbitMQMessageHandler(IEnumerable<string> hosts, string username, string password, 
        string exchange, string queueName, string routingKey)
        : this(hosts, DEFAULT_VIRTUAL_HOST, username, password, 
            exchange, queueName, routingKey, DEFAULT_PORT)
    {
    }

    /// <param name="prefetchCount">Maximum number of unacknowledged messages the broker delivers to this consumer.</param>
    public RabbitMQMessageHandler(IEnumerable<string> hosts, string virtualHost, string username, string password, 
        string exchange, string queueName, string routingKey, int port, ushort prefetchCount = DEFAULT_PREFETCH_COUNT)
    {
        _hosts = [.. hosts];
        _virtualHost = virtualHost;
        _port = port;
        _username = username;
        _password = password;
        _exchange = exchange;
        _queueName = queueName;
        _routingKey = routingKey;
        _prefetchCount = prefetchCount;

        var logMessage = new StringBuilder();
        logMessage.AppendLine("Create RabbitMQ message-handler instance using config:");
        logMessage.AppendLine($" - Hosts: {string.Join(',', _hosts.ToArray())}");
        logMessage.AppendLine($" - VirtualHost: {_virtualHost}");
        logMessage.AppendLine($" - Port: {_port}");
        logMessage.AppendLine($" - UserName: {_username}");
        logMessage.AppendLine($" - Password: {new string('*', _password.Length)}");
        logMessage.AppendLine($" - Exchange: {_exchange}");
        logMessage.AppendLine($" - Queue: {_queueName}");
        logMessage.AppendLine($" - RoutingKey: {_routingKey}");
        logMessage.AppendLine($" - PrefetchCount: {_prefetchCount}");
        logMessage.Append($" - DeadLetterQueue: {GetDeadLetterQueueName(_queueName)}");
        Log.Information(logMessage.ToString());
    }

    public async Task StartAsync(IMessageHandlerCallback callback, CancellationToken cancellationToken = default)
    {
        _callback = callback;

        // Awaiting the pipeline is essential: it makes connection failures retry and, once all
        // retries are exhausted, fault the returned Task so the host fails to start visibly.
        await RabbitMQConnectionRetry.Pipeline.ExecuteAsync(
            async token => await ConnectAndStartConsumingAsync(token), cancellationToken);

        Log.Information("RabbitMQ message-handler started consuming from queue {Queue}.", _queueName);
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        // Start may have failed or never been called, so every resource can be missing.
        if (_channel != null)
        {
            if (_consumerTag != null)
            {
                await _channel.BasicCancelAsync(_consumerTag, cancellationToken: cancellationToken);
            }
            await _channel.CloseAsync(200, "Goodbye", cancellationToken: cancellationToken);
        }

        if (_connection != null)
        {
            await _connection.CloseAsync(cancellationToken: cancellationToken);
        }

        await DisposeConnectionAsync();
    }

    private async Task ConnectAndStartConsumingAsync(CancellationToken cancellationToken)
    {
        try
        {
            var factory = new ConnectionFactory()
            {
                VirtualHost = _virtualHost,
                UserName = _username,
                Password = _password,
                Port = _port,
                // Covers connection loss *after* a successful start (e.g. broker restart):
                // the client reconnects and re-declares exchange, queue, binding and consumer.
                AutomaticRecoveryEnabled = true,
                TopologyRecoveryEnabled = true
            };
            _connection = await factory.CreateConnectionAsync(_hosts, cancellationToken);
            _channel = await _connection.CreateChannelAsync(cancellationToken: cancellationToken);
            await DeclareTopologyAsync(_channel, _exchange, _queueName, _routingKey, _prefetchCount,
                cancellationToken);
            _consumer = new AsyncEventingBasicConsumer(_channel);
            _consumer.ReceivedAsync += Consumer_Received;
            _consumerTag = await _channel.BasicConsumeAsync(_queueName, autoAck: false, consumer: _consumer, cancellationToken: cancellationToken);
        }
        catch
        {
            // Clean up a partially established connection so a retry doesn't leak connections or channels.
            await DisposeConnectionAsync();
            throw;
        }
    }

    private async Task DisposeConnectionAsync()
    {
        if (_channel != null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection != null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }

        _consumer = null;
        _consumerTag = null;
    }

    private Task Consumer_Received(object sender, BasicDeliverEventArgs ea)
    {
        return HandleDeliveryAsync(_channel, _callback, ea.DeliveryTag, ea.BasicProperties, ea.Body,
            ea.CancellationToken);
    }

    /// <summary>
    /// Name of the dead-letter exchange for the specified queue.
    /// </summary>
    public static string GetDeadLetterExchangeName(string queueName) => $"{queueName}.dlx";

    /// <summary>
    /// Name of the dead-letter queue for the specified queue. Messages that could not be handled end up here.
    /// </summary>
    public static string GetDeadLetterQueueName(string queueName) => $"{queueName}.dlq";

    /// <summary>
    /// Declare the exchange, the queue with its dead-letter exchange and dead-letter queue, the binding and the prefetch.
    /// </summary>
    /// <remarks>
    /// The queue's dead-letter argument can't be added to an existing queue: RabbitMQ refuses a redeclare with
    /// different arguments (PRECONDITION_FAILED). Queues created by an earlier version must be deleted once.
    /// </remarks>
    internal static async Task DeclareTopologyAsync(IChannel channel, string exchange, string queueName,
        string routingKey, ushort prefetchCount, CancellationToken cancellationToken)
    {
        string deadLetterExchange = GetDeadLetterExchangeName(queueName);
        string deadLetterQueue = GetDeadLetterQueueName(queueName);

        // Dead-letter exchange + queue. Fanout, so the original routing key of a dead-lettered message doesn't matter.
        await channel.ExchangeDeclareAsync(deadLetterExchange, ExchangeType.Fanout, durable: true, autoDelete: false,
            arguments: null, passive: false, noWait: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: null, passive: false, noWait: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(deadLetterQueue, deadLetterExchange, "", arguments: null, noWait: false,
            cancellationToken: cancellationToken);

        // Main exchange + queue. Rejected messages (nack without requeue) go to the dead-letter exchange.
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Fanout, durable: true, autoDelete: false,
            arguments: null, passive: false, noWait: false, cancellationToken: cancellationToken);
        var queueArguments = new Dictionary<string, object> { { "x-dead-letter-exchange", deadLetterExchange } };
        await channel.QueueDeclareAsync(queueName, durable: true, exclusive: false, autoDelete: false,
            arguments: queueArguments, passive: false, noWait: false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queueName, exchange, routingKey, arguments: null, noWait: false,
            cancellationToken: cancellationToken);

        // Limit the number of unacknowledged messages pushed to this consumer.
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: prefetchCount, global: false,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Pass a received message to the callback and settle it: ack when the callback returns true,
    /// otherwise nack without requeue so the message moves to the dead-letter queue.
    /// </summary>
    /// <remarks>
    /// A message is never left unsettled: an unsettled message blocks a prefetch slot until the channel closes.
    /// </remarks>
    internal static async Task HandleDeliveryAsync(IChannel channel, IMessageHandlerCallback callback,
        ulong deliveryTag, IReadOnlyBasicProperties properties, ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        string messageType = GetMessageType(properties);
        bool handled = false;

        if (messageType == null)
        {
            Log.Error("Received message without a '{Header}' header. Message is dead-lettered.", MESSAGE_TYPE_HEADER);
        }
        else
        {
            try
            {
                string message = Encoding.UTF8.GetString(body.Span);
                handled = await callback.HandleMessageAsync(messageType, message);
                if (!handled)
                {
                    Log.Warning("Message of type {MessageType} was not handled. Message is dead-lettered.", messageType);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error while handling message of type {MessageType}. Message is dead-lettered.",
                    messageType);
            }
        }

        if (handled)
        {
            await channel.BasicAckAsync(deliveryTag, multiple: false, cancellationToken);
        }
        else
        {
            await channel.BasicNackAsync(deliveryTag, multiple: false, requeue: false, cancellationToken);
        }
    }

    private static string GetMessageType(IReadOnlyBasicProperties properties)
    {
        if (properties?.Headers == null ||
            !properties.Headers.TryGetValue(MESSAGE_TYPE_HEADER, out object value))
        {
            return null;
        }

        // Header values arrive from the broker as UTF-8 bytes.
        return value switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            string text => text,
            _ => null
        };
    }
}
