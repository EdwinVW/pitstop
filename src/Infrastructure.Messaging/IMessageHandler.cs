namespace Pitstop.Infrastructure.Messaging;

public interface IMessageHandler
{
    /// <summary>
    /// Connect to the message-broker and start consuming messages.
    /// </summary>
    /// <remarks>
    /// The returned Task completes when the consumer is active. It faults when no connection
    /// could be established, so callers must await it to detect a failed start.
    /// </remarks>
    /// <param name="callback">The callback that handles received messages.</param>
    /// <param name="cancellationToken">Token to cancel connecting (e.g. on host shutdown).</param>
    Task StartAsync(IMessageHandlerCallback callback, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stop consuming messages and close the connection to the message-broker.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the graceful shutdown.</param>
    Task StopAsync(CancellationToken cancellationToken = default);
}
