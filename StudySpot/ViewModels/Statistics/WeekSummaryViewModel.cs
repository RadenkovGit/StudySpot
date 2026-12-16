using StudySpot.Common;

namespace StudySpot.ViewModels.Statistics;

// The study of the current week up to today, without the other figures of the statistics page.
public class WeekSummaryViewModel
{
    public DateOnly From { get; set; }

    public DateOnly To { get; set; }

    public int SessionsCount { get; set; }

    public long TotalMinutes { get; set; }

    public int StudyDaysCount { get; set; }

    public string TotalDuration => DurationText.Format(TotalMinutes);
}
