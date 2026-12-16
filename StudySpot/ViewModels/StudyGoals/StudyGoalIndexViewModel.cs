using StudySpot.Common;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.ViewModels.StudyGoals;

public class StudyGoalIndexViewModel
{
    public DateOnly Today { get; set; }

    public DateOnly CurrentWeekStart { get; set; }

    public DateOnly CurrentWeekEnd => CalendarWeek.EndOf(CurrentWeekStart);

    public StudyGoalListItemViewModel? CurrentGoal { get; set; }

    // The goals of the other weeks.
    public IReadOnlyList<StudyGoalListItemViewModel> Goals { get; set; } = new List<StudyGoalListItemViewModel>();

    public PaginationViewModel Pagination { get; set; } = null!;

    public bool HasGoals => CurrentGoal != null || Pagination.TotalItems > 0;
}
