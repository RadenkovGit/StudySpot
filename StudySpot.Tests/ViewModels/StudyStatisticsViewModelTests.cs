using StudySpot.ViewModels.Statistics;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class StudyStatisticsViewModelTests
{
    [TestCase(0, 0, 0)]
    [TestCase(75, 1, 75)]
    [TestCase(10, 3, 3)]
    [TestCase(11, 3, 4)]
    [TestCase(11, 2, 6)]
    [TestCase(1800, 3, 600)]
    public void TheAverage_IsRoundedToTheNearestMinute(long total, int sessions, long average)
    {
        var model = new StudyStatisticsViewModel { TotalMinutes = total, SessionsCount = sessions };

        Assert.That(model.AverageMinutes, Is.EqualTo(average));
    }

    [Test]
    public void Durations_AreShownInHoursAndMinutes()
    {
        var model = new StudyStatisticsViewModel { TotalMinutes = 6_000_000_000, SessionsCount = 40_000_000, LongestMinutes = 600 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.TotalDuration, Is.EqualTo("100000000 h"));
            Assert.That(model.AverageDuration, Is.EqualTo("2 h 30 min"));
            Assert.That(model.LongestDuration, Is.EqualTo("10 h"));
        }
    }

    [TestCase(1, 3, "33%")]
    [TestCase(2, 3, "67%")]
    [TestCase(3, 3, "100%")]
    [TestCase(5, 1000, "1%")]
    [TestCase(4, 1000, "<1%")]
    [TestCase(3_000_000_000, 6_000_000_000, "50%")]
    public void TheShareOfAPlace_IsRoundedToTheNearestPercent(long minutes, long total, string share)
    {
        var place = new PlaceStatisticsViewModel { Minutes = minutes, PeriodMinutes = total };

        Assert.That(place.Share, Is.EqualTo(share));
    }

    [TestCase(0, 0, 0)]
    [TestCase(0, 60, 0)]
    [TestCase(20, 90, 22)]
    [TestCase(60, 60, 100)]
    [TestCase(3_000_000_000, 6_000_000_000, 50)]
    public void TheBarOfAWeekday_IsRelativeToTheBusiestDay(long minutes, long busiest, long percentage)
    {
        var weekday = new WeekdayStatisticsViewModel { Minutes = minutes, BusiestMinutes = busiest };

        Assert.That(weekday.BarPercentage, Is.EqualTo(percentage));
    }
}
