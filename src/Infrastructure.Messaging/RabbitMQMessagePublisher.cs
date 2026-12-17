namespace Pitstop.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ implementation of the MessagePublisher.
/// </summary>
public sealed class RabbitMQMessagePublisher : IMessagePublisher, IDisposable
{
    private const int DEFAULT_PORT = 5672;
    private const string DEFAULT_VIRTUAL_HOST = "/";
    
    private readonly List<string> _hosts;    
    private readonly string _virtualHost;
    private readonly int _port;
    private readonly string _username;
    private readonly string _password;
    private readonly string _exchange;
    private IConnection _connection;
    private IChannel _channel;

    // Guards connection setup so concurrent publish calls don't each create a connection.
    private readonly SemaphoreSlim _connectLock = new(1, 1);

    public RabbitMQMessagePublisher(string host, string username, string password, string exchange, int port)
    : this(new List<string>() { host }, DEFAULT_VIRTUAL_HOST, username, password, exchange, port)
    {
    }

    public RabbitMQMessagePublisher(string host, string virtualHost, string username, string password, string exchange)
        : this(new List<string>() { host }, virtualHost, username, password, exchange, DEFAULT_PORT)
    {
    }

    public RabbitMQMessagePublisher(string host, string virtualHost, string username, string password, string exchange, int port)
        : this(new List<string>() { host }, virtualHost, username, password, exchange, port)
    {
    }

    public RabbitMQMessagePublisher(string host, string username, string password, string exchange)
        : this(new List<string>() { host }, DEFAULT_VIRTUAL_HOST, username, password, exchange, DEFAULT_PORT)
    {
    }  

    public RabbitMQMessagePublisher(IEnumerable<string> hosts, string username, string password, string exchange)
        : this(hosts, DEFAULT_VIRTUAL_HOST, username, password, exchange, DEFAULT_PORT)
    {
    }

    public RabbitMQMessagePublisher(IEnumerable<string> hosts, string virtualHost, string username, string password, string exchange, int port)
    {
        _hosts = [.. hosts];
        _port = port;
        _virtualHost = virtualHost;
        _username = username;
        _password = password;
        _exchange = exchange;

        var logMessage = new StringBuilder();
        logMessage.AppendLine("Create RabbitMQ message-publisher instance using config:");
        logMessage.AppendLine($" - Hosts: {string.Join(',', _hosts.ToArray())}");
        logMessage.AppendLine($" - VirtualHost: {_virtualHost}");
        logMessage.AppendLine($" - Port: {_port}");
        logMessage.AppendLine($" - UserName: {_username}");
        logMessage.AppendLine($" - Password: {new string('*', _password.Length)}");
        logMessage.Append($" - Exchange: {_exchange}");
        Log.Information(logMessage.ToString());

        // The connection is established on the first publish: a constructor cannot await,
        // and awaiting is required for the retry pipeline to see connection failures.
    }

    /// <summary>
    /// Publish a message.
    /// </summary>
    /// <param name="messageType">Type of the message.</param>
    /// <param name="message">The message to publish.</param>
    /// <param name="routingKey">The routingkey to use (RabbitMQ specific).</param>
    public async Task PublishMessageAsync(string messageType, object message, string routingKey)
    {
        await EnsureConnectedAsync();

        string data = MessageSerializer.Serialize(message);
        var body = Encoding.UTF8.GetBytes(data);
        var properties = new BasicProperties
        {
            Headers = new Dictionary<string, object> { { "MessageType", messageType } }
        };
        await _channel.BasicPublishAsync(_exchange, routingKey, false, properties, body);
    }

    private async Task EnsureConnectedAsync()
    {
        if (_channel != null)
        {
            return;
        }

        await _connectLock.WaitAsync();
        try
        {
            // Re-check: another caller may have connected while this one waited for the lock.
            if (_channel == null)
            {
                await RabbitMQConnectionRetry.Pipeline.ExecuteAsync(
                    async token => await ConnectAsync(token), CancellationToken.None);
            }
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        IConnection connection = null;
        try
        {
            var factory = new ConnectionFactory()
            {
                VirtualHost = _virtualHost,
                UserName = _username,
                Password = _password,
                Port = _port,
                // Covers connection loss *after* a successful connect (e.g. broker restart).
                AutomaticRecoveryEnabled = true
            };
            connection = await factory.CreateConnectionAsync(_hosts, cancellationToken);
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(_exchange, "fanout", durable: true, autoDelete: false,
                cancellationToken: cancellationToken);

            // Only assign the fields once fully set up: a non-null _channel signals "connected".
            _connection = connection;
            _channel = channel;
        }
        catch
        {
            // Clean up a partially established connection so a retry doesn't leak connections.
            // Disposing the connection also disposes its channels.
            connection?.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _channel?.Dispose();
        _channel = null;
        _connection?.Dispose();
        _connection = null;
    }

    ~RabbitMQMessagePublisher()
    {
        Dispose();
    }
}