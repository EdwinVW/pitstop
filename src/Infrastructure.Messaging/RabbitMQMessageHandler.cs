namespace Pitstop.Infrastructure.Messaging;

public class RabbitMQMessageHandler : IMessageHandler
{
    private const int DEFAULT_PORT = 5672;
    private const string DEFAULT_VIRTUAL_HOST = "/";
    
    private readonly List<string> _hosts;
    private readonly string _username;
    private readonly string _virtualHost;
    private readonly string _password;
    private readonly string _exchange;
    private readonly string _queueName;
    private readonly string _routingKey;
    private readonly int _port;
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

    public RabbitMQMessageHandler(IEnumerable<string> hosts, string virtualHost, string username, string password, 
        string exchange, string queueName, string routingKey, int port)
    {
        _hosts = [.. hosts];
        _virtualHost = virtualHost;
        _port = port;
        _username = username;
        _password = password;
        _exchange = exchange;
        _queueName = queueName;
        _routingKey = routingKey;

        var logMessage = new StringBuilder();
        logMessage.AppendLine("Create RabbitMQ message-handler instance using config:");
        logMessage.AppendLine($" - Hosts: {string.Join(',', _hosts.ToArray())}");
        logMessage.AppendLine($" - VirtualHost: {_virtualHost}");
        logMessage.AppendLine($" - Port: {_port}");
        logMessage.AppendLine($" - UserName: {_username}");
        logMessage.AppendLine($" - Password: {new string('*', _password.Length)}");
        logMessage.AppendLine($" - Exchange: {_exchange}");
        logMessage.AppendLine($" - Queue: {_queueName}");
        logMessage.Append($" - RoutingKey: {_routingKey}");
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
            await _channel.ExchangeDeclareAsync(_exchange, "fanout", durable: true, autoDelete: false,
                cancellationToken: cancellationToken);
            await _channel.QueueDeclareAsync(_queueName, durable: true, autoDelete: false, exclusive: false,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(_queueName, _exchange, _routingKey, cancellationToken: cancellationToken);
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

    private async Task Consumer_Received(object sender, BasicDeliverEventArgs ea)
    {
        if (await HandleEvent(ea))
        {
            await _channel.BasicAckAsync(ea.DeliveryTag, false);
        }
    }

    private Task<bool> HandleEvent(BasicDeliverEventArgs ea)
    {
        // determine message type
        string messageType = Encoding.UTF8.GetString((byte[])ea.BasicProperties.Headers["MessageType"]);

        // get body
        string body = Encoding.UTF8.GetString(ea.Body.ToArray());

        // call callback to handle the message
        return _callback.HandleMessageAsync(messageType, body);
    }
}