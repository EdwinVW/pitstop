namespace Pitstop.TestUtils;

/// <summary>
/// TimeProvider with a settable clock, in UTC (so local time equals UTC time in the tests). Shared by the test projects.
/// </summary>
/// <remarks>
/// Written here instead of taking a dependency on Microsoft.Extensions.TimeProvider.Testing:
/// the tests only need a settable "now".
/// </remarks>
public class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public FakeTimeProvider(DateTime start)
    {
        _utcNow = new DateTimeOffset(start, TimeSpan.Zero);
    }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}
