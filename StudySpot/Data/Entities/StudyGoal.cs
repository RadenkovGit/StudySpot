namespace StudySpot.Data.Entities;

public class StudyGoal
{
    public int Id { get; set; }

    public string UserId { get; set; } = null!;

    public ApplicationUser User { get; set; } = null!;

    // Always a Monday.
    public DateOnly WeekStartDate { get; set; }

    public int TargetMinutes { get; set; }
}
