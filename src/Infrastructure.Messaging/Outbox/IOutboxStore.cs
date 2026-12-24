namespace Pitstop.Infrastructure.Messaging.Outbox;

/// <summary>
/// Storage of the outbox: the messages an application stored in the same transaction as its data, and that
/// still have to be published. Implemented by the application, on its own database.
/// </summary>
public interface IOutboxStore
{
    /// <summary>
    /// Get the oldest messages that haven't been published yet, in the order they must be published.
    /// </summary>
    /// <param name="maxCount">The maximum number of messages to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<PendingOutboxMessage>> GetPendingAsync(int maxCount, CancellationToken cancellationToken);

    /// <summary>
    /// Mark a message as published, so it isn't returned by <see cref="GetPendingAsync"/> again.
    /// The store may also delete it.
    /// </summary>
    /// <param name="message">The message that was published.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    Task MarkPublishedAsync(PendingOutboxMessage message, CancellationToken cancellationToken);
}
