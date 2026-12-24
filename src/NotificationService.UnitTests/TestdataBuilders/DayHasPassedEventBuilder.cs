namespace Pitstop.NotificationService.UnitTests.TestdataBuilders;

public class DayHasPassedEventBuilder
{
    private DateOnly? _date = DateOnly.FromDateTime(DateTime.Today);

    public DayHasPassedEventBuilder WithDate(DateOnly? date)
    {
        _date = date;
        return this;
    }

    public Pitstop.NotificationService.Events.DayHasPassed Build()
    {
        return new Pitstop.NotificationService.Events.DayHasPassed(Guid.NewGuid(), _date);
    }
}
