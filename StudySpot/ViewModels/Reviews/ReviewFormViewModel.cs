using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.ViewModels.Reviews;

public class ReviewFormViewModel
{
    private string comment = string.Empty;

    [BindNever]
    public int StudyPlaceId { get; set; }

    [BindNever]
    public string PlaceName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please select a rating.")]
    [Range(ReviewMinRating, ReviewMaxRating)]
    public int? Rating { get; set; }

    // A browser counts a line break as one character in its length limit but sends two.
    [Required(ErrorMessage = "Please enter a comment.")]
    [StringLength(ReviewCommentMaxLength, MinimumLength = ReviewCommentMinLength)]
    public string Comment
    {
        get => comment;
        set => comment = value?.ReplaceLineEndings("\n").Trim() ?? string.Empty;
    }
}
