namespace Pitstop.Infrastructure.Messaging.Outbox;

/// <summary>
/// A message in the outbox that hasn't been published yet.
/// </summary>
/// <param name="Key">Identifies the message in the outbox store. The format is up to the store.</param>
/// <param name="MessageType">The message type, published as the 'MessageType' header.</param>
/// <param name="Message">The message to publish. The publisher serializes it with <see cref="MessageSerializer"/>.</param>
public record PendingOutboxMessage(string Key, string MessageType, object Message);
