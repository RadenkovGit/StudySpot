using StudySpot.ViewModels.Statistics;

namespace StudySpot.Services;

public interface IStudyStatisticsService
{
    // Calculated from the sessions of the user on every call. Sessions dated after today are not counted.
    Task<StudyStatisticsViewModel> GetAsync(StatisticsPeriod period, string userId);

    // The sessions, study time and study days of "This week", in a single query.
    Task<WeekSummaryViewModel> GetWeekSummaryAsync(string userId);
}
