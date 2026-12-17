using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Data.Entities;

public class Review
{
    public int Id { get; set; }

    public int StudyPlaceId { get; set; }

    public StudyPlace StudyPlace { get; set; } = null!;

    public string UserId { get; set; } = null!;

    public ApplicationUser User { get; set; } = null!;

    public int Rating { get; set; }

    [Required]
    [MaxLength(ReviewCommentMaxLength)]
    public string Comment { get; set; } = string.Empty;

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public ICollection<ReviewReport> Reports { get; set; } = new List<ReviewReport>();
}
