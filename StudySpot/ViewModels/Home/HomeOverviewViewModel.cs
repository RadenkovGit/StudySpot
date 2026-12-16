using StudySpot.ViewModels.Statistics;
using StudySpot.ViewModels.StudyGoals;
using StudySpot.ViewModels.StudySessions;

namespace StudySpot.ViewModels.Home;

// The home page of a signed-in user.
public class HomeOverviewViewModel
{
    public WeekSummaryViewModel Week { get; set; } = null!;

    // Null when there is no goal for the current week.
    public StudyGoalListItemViewModel? Goal { get; set; }

    public IReadOnlyList<StudySessionListItemViewModel> RecentSessions { get; set; } = new List<StudySessionListItemViewModel>();
}
