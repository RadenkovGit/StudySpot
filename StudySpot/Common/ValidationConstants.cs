namespace StudySpot.Common;

public static class ValidationConstants
{
    public const int PlaceTypeNameMaxLength = 30;

    public const int PlaceNameMinLength = 2;
    public const int PlaceNameMaxLength = 80;
    public const int PlaceLocationMinLength = 2;
    public const int PlaceLocationMaxLength = 120;
    public const int PlaceNotesMaxLength = 500;

    public const int SessionMinDurationMinutes = 5;
    public const int SessionMaxDurationMinutes = 600;
    public const int SessionNotesMaxLength = 200;
    public static readonly DateOnly SessionMinDate = new(2000, 1, 1);

    public const int ReviewMinRating = 1;
    public const int ReviewMaxRating = 5;
    public const int ReviewCommentMinLength = 5;
    public const int ReviewCommentMaxLength = 500;

    public const int ReviewReportDetailsMaxLength = 300;

    public const int StudyGoalMinTargetMinutes = 5;
    // A whole week.
    public const int StudyGoalMaxHours = 7 * 24;
    public const int StudyGoalMaxTargetMinutes = StudyGoalMaxHours * 60;

    public const int EmailMaxLength = 256;
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 100;
    public const string PasswordPattern = "^(?=.*[a-z])(?=.*[A-Z])(?=.*[0-9]).*$";
}
