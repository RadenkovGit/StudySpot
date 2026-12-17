using StudySpot.ViewModels.ReviewReports;

namespace StudySpot.Services;

// The reviews of public places can be reported by everyone except their author, once per user.
public interface IReviewReportService
{
    // Whether the user can report the review now, with what the form shows about it.
    // The form is null when there is no such review on a public place.
    Task<(ReviewReportResult Result, ReviewReportFormViewModel? Form)> CheckAsync(int reviewId, string userId);

    Task<ReviewReportResult> CreateAsync(int reviewId, ReviewReportFormViewModel model, string userId);
}
