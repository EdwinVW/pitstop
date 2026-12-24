using System.Threading.Channels;

namespace Pitstop.Infrastructure.Messaging.Outbox;

/// <summary>
/// In-process <see cref="IOutboxSignal"/>: a channel with room for one signal. A pending signal is enough to make
/// the dispatcher do one more cycle, so further signals are dropped until it has been read.
/// </summary>
public sealed class OutboxSignal : IOutboxSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify()
    {
        _channel.Writer.TryWrite(true);
    }

    /// <summary>
    /// Wait until a signal arrives, and consume it.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait with an <see cref="OperationCanceledException"/>.</param>
    internal async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _channel.Reader.ReadAsync(cancellationToken);
    }
}
