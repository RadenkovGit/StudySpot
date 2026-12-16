using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.ViewModels.StudyGoals;

// The target is entered as hours and minutes and stored as minutes.
public class StudyGoalTargetViewModel : IValidatableObject
{
    public const string HoursError = "The hours must be between 0 and 168.";
    public const string MinutesError = "The minutes must be between 0 and 59.";
    public const string TotalError = "The total target must be between 5 minutes and 168 hours.";

    [Required(ErrorMessage = "Please enter the hours (0 if there are none).")]
    [Range(0, StudyGoalMaxHours, ErrorMessage = HoursError)]
    public int? Hours { get; set; }

    [Required(ErrorMessage = "Please enter the minutes (0 if there are none).")]
    [Range(0, 59, ErrorMessage = MinutesError)]
    public int? Minutes { get; set; }

    public int TargetMinutes => (Hours ?? 0) * 60 + (Minutes ?? 0);

    // Runs only after the hours and the minutes are valid on their own.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TargetMinutes < StudyGoalMinTargetMinutes || TargetMinutes > StudyGoalMaxTargetMinutes)
        {
            yield return new ValidationResult(TotalError, new[] { nameof(Hours) });
        }
    }
}
