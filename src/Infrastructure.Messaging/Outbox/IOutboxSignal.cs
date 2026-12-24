namespace Pitstop.Infrastructure.Messaging.Outbox;

/// <summary>
/// Wakes up the outbox dispatcher, so new messages are published right away instead of at the next poll.
/// </summary>
public interface IOutboxSignal
{
    /// <summary>
    /// Signal that new messages were stored in the outbox. Call it after the transaction was committed.
    /// Never blocks and never throws; signals that arrive while the dispatcher is busy are combined into one.
    /// </summary>
    void Notify();
}
