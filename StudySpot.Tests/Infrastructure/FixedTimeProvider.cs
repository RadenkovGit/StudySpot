namespace StudySpot.Tests.Infrastructure;

// A clock that shows the chosen day until a test moves it.
public sealed class FixedTimeProvider : TimeProvider
{
    public FixedTimeProvider(DateOnly today)
    {
        Today = today;
    }

    public DateOnly Today { get; set; }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => new(Today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
}
