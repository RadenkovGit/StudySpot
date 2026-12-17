using StudySpot.ViewModels.Pagination;

namespace StudySpot.ViewModels.Admin;

public class ReportedReviewDetailsViewModel
{
    public ReportedReviewViewModel Review { get; set; } = null!;

    // The newest reports first.
    public PagedResult<ReviewReportItemViewModel> Reports { get; set; } = null!;

    // The review was edited after some of the reports were made.
    public bool HasReportsBeforeEdit { get; set; }
}
