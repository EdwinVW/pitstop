namespace Pitstop.CustomerManagementAPI.Model;

/// <summary>
/// An event that is stored in the same transaction as the data it belongs to, and that still has to be
/// published (transactional outbox). The outbox dispatcher publishes it and then deletes the row.
/// </summary>
public class OutboxMessage
{
    /// <summary>
    /// Database-generated, increasing number: the order in which the messages are published.
    /// </summary>
    public long Sequence { get; set; }
    public Guid MessageId { get; set; }
    public string MessageType { get; set; }

    /// <summary>
    /// The message as JSON, serialized with <see cref="MessageSerializer"/>: exactly what is published.
    /// </summary>
    public string Data { get; set; }
    public DateTime CreatedAt { get; set; }

    public static OutboxMessage CreateFrom(Event e)
    {
        return new OutboxMessage
        {
            MessageId = e.MessageId,
            MessageType = e.MessageType,
            Data = MessageSerializer.Serialize(e),
            CreatedAt = DateTime.UtcNow
        };
    }
}
