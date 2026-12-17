using StudySpot.Data.Entities;

namespace StudySpot.ViewModels.Admin;

public class ReviewReportItemViewModel
{
    public ReviewReportReason Reason { get; set; }

    public string? Details { get; set; }

    public DateTime CreatedOnUtc { get; set; }
}
