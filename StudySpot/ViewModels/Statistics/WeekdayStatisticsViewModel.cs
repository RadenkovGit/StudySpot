using StudySpot.Common;

namespace StudySpot.ViewModels.Statistics;

public class WeekdayStatisticsViewModel
{
    public DayOfWeek Day { get; set; }

    public long Minutes { get; set; }

    // The study time of the most active day of the week in the period.
    public long BusiestMinutes { get; set; }

    public long BarPercentage => BusiestMinutes == 0 ? 0 : Minutes * 100 / BusiestMinutes;

    public string Duration => DurationText.Format(Minutes);
}
