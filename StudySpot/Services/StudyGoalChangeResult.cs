namespace StudySpot.Services;

public enum StudyGoalChangeResult
{
    Success,
    NotFound,
    PastWeek,
    DuplicateWeek,
    UnsupportedDate
}
