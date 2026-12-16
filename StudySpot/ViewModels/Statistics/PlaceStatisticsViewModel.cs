using StudySpot.Common;

namespace StudySpot.ViewModels.Statistics;

public class PlaceStatisticsViewModel
{
    public int PlaceId { get; set; }

    // Null when the user can no longer see the place.
    public string? Name { get; set; }

    public int SessionsCount { get; set; }

    public long Minutes { get; set; }

    // The study time of all places in the period, not only of the listed ones.
    public long PeriodMinutes { get; set; }

    public string Duration => DurationText.Format(Minutes);

    // To the nearest percent. A small share is not shown as no time at all.
    public string Share
    {
        get
        {
            var percentage = (Minutes * 100 + PeriodMinutes / 2) / PeriodMinutes;

            return percentage == 0 ? "<1%" : $"{percentage}%";
        }
    }
}
