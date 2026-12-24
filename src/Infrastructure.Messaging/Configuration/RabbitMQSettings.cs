namespace Pitstop.Infrastructure.Messaging.Configuration;

/// <summary>
/// RabbitMQ connection settings read from one configuration section.
/// </summary>
/// <remarks>
/// <see cref="Queue"/>, <see cref="RoutingKey"/> and <see cref="PrefetchCount"/> are only used by the message-handler.
/// </remarks>
public sealed record RabbitMQSettings(
    string Host,
    string VirtualHost,
    int Port,
    string UserName,
    string Password,
    string Exchange,
    string Queue,
    string RoutingKey,
    ushort PrefetchCount);
