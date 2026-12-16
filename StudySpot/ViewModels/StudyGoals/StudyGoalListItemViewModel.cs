using StudySpot.Common;

namespace StudySpot.ViewModels.StudyGoals;

public class StudyGoalListItemViewModel
{
    public int Id { get; set; }

    public DateOnly WeekStartDate { get; set; }

    public int TargetMinutes { get; set; }

    public StudyGoalStatus Status { get; set; }

    // Minutes of the sessions of the week, up to today. Only the goals page and the home page fill them.
    public long StudiedMinutes { get; set; }

    public DateOnly WeekEndDate => CalendarWeek.EndOf(WeekStartDate);

    public string Target => DurationText.Format(TargetMinutes);

    public bool CanChange => Status != StudyGoalStatus.Past;

    public bool IsAchieved => StudiedMinutes >= TargetMinutes;

    // Rounded down, so 100% is never shown before the target is reached.
    public long Percentage => StudiedMinutes * 100 / TargetMinutes;

    public long BarPercentage => Math.Min(Percentage, 100);

    public string Studied => DurationText.Format(StudiedMinutes);

    public string Remaining => DurationText.Format(Math.Max(TargetMinutes - StudiedMinutes, 0));

    public string Extra => DurationText.Format(Math.Max(StudiedMinutes - TargetMinutes, 0));
}
