using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.Services;

// The work of the administrators on reviews that have pending reports. Only those reviews can be reached.
public interface IReviewModerationService
{
    Task<PagedResult<ReportedReviewListItemViewModel>> GetPageAsync(int page);

    // Null when the review does not exist or has no reports.
    Task<ReportedReviewViewModel?> GetAsync(int id);

    Task<ReportedReviewDetailsViewModel?> GetDetailsAsync(int id, int reportsPage);

    // Removes the reports and keeps the review.
    Task<ReviewModerationResult> DismissAsync(int id, ReviewModerationCheckViewModel seen);

    // Removes the review. The database removes its reports with it.
    Task<ReviewModerationResult> DeleteAsync(int id, ReviewModerationCheckViewModel seen);
}
