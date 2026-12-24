using Microsoft.Extensions.Hosting;

namespace Pitstop.Infrastructure.Messaging.Outbox;

/// <summary>
/// Publishes the messages in the outbox. Runs as a hosted service in the application that owns the outbox.
/// </summary>
/// <remarks>
/// <para>A cycle publishes all pending messages in order. A cycle starts when the application signals new
/// messages (<see cref="IOutboxSignal"/>), and otherwise every polling interval. The interval is the safety net
/// for messages whose signal was missed, e.g. because the application stopped right after the commit, or
/// because the broker was down.</para>
/// <para>Delivery is at-least-once: a message is marked as published after the publish, so a crash in between,
/// or a second instance of the application on the same database, can publish it twice. Consumers must be
/// idempotent.</para>
/// </remarks>
public sealed class OutboxDispatcher : BackgroundService
{
    public static readonly TimeSpan DEFAULT_POLLING_INTERVAL = TimeSpan.FromSeconds(5);
    internal const int BATCH_SIZE = 100;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMessagePublisher _messagePublisher;
    private readonly OutboxSignal _signal;
    private readonly TimeSpan _pollingInterval;
    private readonly TimeProvider _timeProvider;

    public OutboxDispatcher(IServiceScopeFactory scopeFactory, IMessagePublisher messagePublisher,
        OutboxSignal signal, TimeSpan pollingInterval, TimeProvider timeProvider)
    {
        _scopeFactory = scopeFactory;
        _messagePublisher = messagePublisher;
        _signal = signal;
        _pollingInterval = pollingInterval;
        _timeProvider = timeProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The first cycle runs right away: it publishes what was left over when the application stopped.
        while (!stoppingToken.IsCancellationRequested)
        {
            await DispatchPendingAsync(stoppingToken);
            await WaitForSignalOrIntervalAsync(stoppingToken);
        }
    }

    /// <summary>
    /// Publish all pending messages, in order. Stops at the first message that fails; that message and the ones
    /// after it are tried again in the next cycle. Never throws, except when the application stops.
    /// </summary>
    /// <returns>The number of messages published.</returns>
    internal async Task<int> DispatchPendingAsync(CancellationToken cancellationToken)
    {
        int publishedCount = 0;
        try
        {
            // A scope per cycle: the store may depend on scoped services, like an EF DbContext.
            using IServiceScope scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IOutboxStore>();

            IReadOnlyList<PendingOutboxMessage> batch;
            do
            {
                batch = await store.GetPendingAsync(BATCH_SIZE, cancellationToken);
                foreach (PendingOutboxMessage message in batch)
                {
                    await _messagePublisher.PublishMessageAsync(message.MessageType, message.Message, "");
                    await store.MarkPublishedAsync(message, cancellationToken);
                    publishedCount++;
                }
            }
            while (batch.Count == BATCH_SIZE);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Stopping keeps the order (a later message is never published before an earlier one), and an outage
            // of the broker or the database gives one log entry per cycle instead of one per message.
            Log.Error(ex, "Error while publishing the outbox. Published {Count} message(s) in this cycle; " +
                "the rest is retried in the next cycle.", publishedCount);
        }
        return publishedCount;
    }

    private async Task WaitForSignalOrIntervalAsync(CancellationToken stoppingToken)
    {
        using var intervalCts = new CancellationTokenSource(_pollingInterval, _timeProvider);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, intervalCts.Token);
        try
        {
            await _signal.WaitAsync(linkedCts.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // The polling interval passed without a signal.
        }
    }
}
