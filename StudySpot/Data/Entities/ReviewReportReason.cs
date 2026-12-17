using System.ComponentModel.DataAnnotations;

namespace StudySpot.Data.Entities;

// The numbers are stored in the database, so they must not change.
public enum ReviewReportReason
{
    [Display(Name = "Spam or advertising")]
    Spam = 1,

    [Display(Name = "Offensive or abusive content")]
    Offensive = 2,

    [Display(Name = "Misleading information")]
    Misleading = 3,

    [Display(Name = "Irrelevant content")]
    Irrelevant = 4,

    [Display(Name = "Other")]
    Other = 5
}
