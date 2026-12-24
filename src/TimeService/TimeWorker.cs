namespace Pitstop.TimeService;

/// <summary>
/// Publishes a DayHasPassed event when the (local) date changes.
/// </summary>
public class TimeWorker : BackgroundService
{
    private static readonly TimeSpan CHECK_INTERVAL = TimeSpan.FromMinutes(1);

    private readonly IMessagePublisher _messagePublisher;
    private readonly TimeProvider _timeProvider;
    private DateOnly _lastDate;

    public TimeWorker(IMessagePublisher messagePublisher, TimeProvider timeProvider)
    {
        _messagePublisher = messagePublisher;
        _timeProvider = timeProvider;
        _lastDate = GetToday();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A cancelled stoppingToken (host shutdown) ends the wait with an OperationCanceledException,
        // which BackgroundService treats as a normal stop.
        using var timer = new PeriodicTimer(CHECK_INTERVAL, _timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CheckForDayChangeAsync();
        }
    }

    /// <summary>
    /// Publish DayHasPassed when the date differs from the date of the last check.
    /// </summary>
    /// <remarks>
    /// Comparing dates (instead of measuring 24 hours from the start time) makes the event fire at the
    /// date boundary, also when the service restarts every day. When publishing fails, the last date is
    /// not updated, so the next check tries again. An exception never stops the worker.
    /// </remarks>
    internal async Task CheckForDayChangeAsync()
    {
        DateOnly today = GetToday();
        if (today == _lastDate)
        {
            return;
        }

        try
        {
            DayHasPassed e = new DayHasPassed(Guid.NewGuid(), today);
            await _messagePublisher.PublishMessageAsync(e.MessageType, e, "");
            _lastDate = today;
            Log.Information("Day has passed! Published DayHasPassed for {Date}.", today);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Error publishing DayHasPassed. Retrying at the next check.");
        }
    }

    private DateOnly GetToday()
    {
        return DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
    }
}
