using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace StudySpot.ViewModels.StudyGoals;

public class StudyGoalFormViewModel : StudyGoalTargetViewModel
{
    // Any date of the wanted week.
    [Required(ErrorMessage = "Please choose a date in the week.")]
    [Display(Name = "Week (any day in it)")]
    public DateOnly? Date { get; set; }

    // Limits of the date input in its yyyy-MM-dd format.
    [BindNever]
    public string MinDate { get; set; } = string.Empty;

    [BindNever]
    public string MaxDate { get; set; } = string.Empty;
}
