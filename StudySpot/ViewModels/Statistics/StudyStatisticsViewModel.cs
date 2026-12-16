using StudySpot.Common;

namespace StudySpot.ViewModels.Statistics;

public class StudyStatisticsViewModel
{
    public StatisticsPeriod Period { get; set; }

    // Null when the period has no beginning.
    public DateOnly? From { get; set; }

    public DateOnly To { get; set; }

    // False only when the user has not recorded any sessions at all, whatever the period is.
    public bool HasSessions { get; set; }

    public int SessionsCount { get; set; }

    public long TotalMinutes { get; set; }

    public int LongestMinutes { get; set; }

    public int StudyDaysCount { get; set; }

    public int PlacesCount { get; set; }

    public IReadOnlyList<PlaceStatisticsViewModel> TopPlaces { get; set; } = new List<PlaceStatisticsViewModel>();

    // Always all seven days, from Monday to Sunday.
    public IReadOnlyList<WeekdayStatisticsViewModel> Weekdays { get; set; } = new List<WeekdayStatisticsViewModel>();

    // To the nearest minute, with half a minute rounded up.
    public long AverageMinutes => SessionsCount == 0 ? 0 : (TotalMinutes + SessionsCount / 2) / SessionsCount;

    public string TotalDuration => DurationText.Format(TotalMinutes);

    public string AverageDuration => DurationText.Format(AverageMinutes);

    public string LongestDuration => DurationText.Format(LongestMinutes);
}
