using Microsoft.AspNetCore.Mvc.ModelBinding;
using StudySpot.Common;

namespace StudySpot.ViewModels.StudyGoals;

// Only the target can be edited. The week is shown, but never read from the request.
public class StudyGoalEditViewModel : StudyGoalTargetViewModel
{
    [BindNever]
    public int Id { get; set; }

    [BindNever]
    public DateOnly WeekStartDate { get; set; }

    public DateOnly WeekEndDate => CalendarWeek.EndOf(WeekStartDate);
}
