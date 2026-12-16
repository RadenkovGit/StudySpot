using StudySpot.Common;

namespace StudySpot.ViewModels.StudyGoals;

public class StudyGoalListItemViewModel
{
    public int Id { get; set; }

    public DateOnly WeekStartDate { get; set; }

    public int TargetMinutes { get; set; }

    public StudyGoalStatus Status { get; set; }

    public DateOnly WeekEndDate => CalendarWeek.EndOf(WeekStartDate);

    public string Target => DurationText.Format(TargetMinutes);

    public bool CanChange => Status != StudyGoalStatus.Past;
}
