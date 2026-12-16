namespace StudySpot.Common;

// Weeks start on Monday and end on Sunday.
public static class CalendarWeek
{
    // The Sunday of the last week that is complete. The week after it ends after the last date of the calendar.
    public static readonly DateOnly LastSupportedDate = StartOf(DateOnly.MaxValue).AddDays(-1);

    // 1 January 0001, the first date of the calendar, is a Monday, so this never goes before it.
    public static DateOnly StartOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static DateOnly EndOf(DateOnly date)
    {
        var start = StartOf(date);

        return start > LastSupportedDate ? DateOnly.MaxValue : start.AddDays(6);
    }
}
