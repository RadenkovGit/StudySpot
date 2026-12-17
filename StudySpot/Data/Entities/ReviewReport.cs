using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Data.Entities;

// A request to an administrator to look at a review. It is pending as long as it exists.
public class ReviewReport
{
    public int Id { get; set; }

    public int ReviewId { get; set; }

    public Review Review { get; set; } = null!;

    public string ReporterId { get; set; } = null!;

    public ApplicationUser Reporter { get; set; } = null!;

    public ReviewReportReason Reason { get; set; }

    [MaxLength(ReviewReportDetailsMaxLength)]
    public string? Details { get; set; }

    public DateTime CreatedOnUtc { get; set; }
}
