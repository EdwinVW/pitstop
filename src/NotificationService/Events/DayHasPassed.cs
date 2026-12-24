namespace Pitstop.NotificationService.Events;

public class DayHasPassed : Event
{
    /// <summary>
    /// The date that just started. Null for a message from a TimeService version that didn't send the date.
    /// </summary>
    public readonly DateOnly? Date;

    public DayHasPassed(Guid messageId, DateOnly? date) : base(messageId)
    {
        Date = date;
    }
}
