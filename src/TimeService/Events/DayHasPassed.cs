namespace Pitstop.TimeService.Events;

public class DayHasPassed : Event
{
    /// <summary>
    /// The date that just started: "today" for the consumers.
    /// </summary>
    public readonly DateOnly Date;

    public DayHasPassed(Guid messageId, DateOnly date) : base(messageId)
    {
        Date = date;
    }
}
