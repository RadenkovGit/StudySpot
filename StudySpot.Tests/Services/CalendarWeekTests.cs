using StudySpot.Common;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Unit")]
public class CalendarWeekTests
{
    [TestCase("2026-12-14", "2026-12-14", "2026-12-20")]
    [TestCase("2026-12-16", "2026-12-14", "2026-12-20")]
    [TestCase("2026-12-20", "2026-12-14", "2026-12-20")]
    [TestCase("2026-12-21", "2026-12-21", "2026-12-27")]
    // A week that belongs to two years.
    [TestCase("2026-12-31", "2026-12-28", "2027-01-03")]
    [TestCase("2027-01-01", "2026-12-28", "2027-01-03")]
    [TestCase("2027-01-04", "2027-01-04", "2027-01-10")]
    // 29 February of a leap year.
    [TestCase("2028-02-29", "2028-02-28", "2028-03-05")]
    // The ends of the calendar.
    [TestCase("0001-01-01", "0001-01-01", "0001-01-07")]
    [TestCase("9999-12-26", "9999-12-20", "9999-12-26")]
    [TestCase("9999-12-31", "9999-12-27", "9999-12-31")]
    public void Week_StartsOnMondayAndEndsOnSunday(string date, string monday, string sunday)
    {
        var day = DateOnly.Parse(date);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CalendarWeek.StartOf(day), Is.EqualTo(DateOnly.Parse(monday)));
            Assert.That(CalendarWeek.EndOf(day), Is.EqualTo(DateOnly.Parse(sunday)));
        }
    }

    [Test]
    public void LastSupportedDate_IsTheSundayOfTheLastCompleteWeek()
    {
        Assert.That(CalendarWeek.LastSupportedDate, Is.EqualTo(new DateOnly(9999, 12, 26)));
    }
}
