using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using StudySpot.Data.Entities;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.ViewModels.ReviewReports;

public class ReviewReportFormViewModel
{
    private string? details;

    // The reported review, shown above the form. None of it is taken from the request.
    [BindNever]
    public int ReviewId { get; set; }

    [BindNever]
    public int StudyPlaceId { get; set; }

    [BindNever]
    public string PlaceName { get; set; } = string.Empty;

    [BindNever]
    public int ReviewRating { get; set; }

    [BindNever]
    public string ReviewComment { get; set; } = string.Empty;

    // The page of the reviews that the user came from.
    [BindNever]
    public int ReviewsPage { get; set; }

    [Required(ErrorMessage = "Please select a reason.")]
    [EnumDataType(typeof(ReviewReportReason), ErrorMessage = "Please select a reason.")]
    public ReviewReportReason? Reason { get; set; }

    // Trimmed on binding, so the length rule sees what is stored. A browser counts a line break as one character.
    [Display(Name = "Additional details (optional)")]
    [StringLength(ReviewReportDetailsMaxLength, ErrorMessage = "The details can be at most {1} characters.")]
    public string? Details
    {
        get => details;
        set => details = string.IsNullOrWhiteSpace(value) ? null : value.ReplaceLineEndings("\n").Trim();
    }
}
