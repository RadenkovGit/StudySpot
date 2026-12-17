using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.ReviewReports;

namespace StudySpot.Services;

public class ReviewReportService : IReviewReportService
{
    private readonly StudySpotDbContext context;

    public ReviewReportService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<(ReviewReportResult Result, ReviewReportFormViewModel? Form)> CheckAsync(int reviewId, string userId)
    {
        var review = await context.Reviews
            .AsNoTracking()
            .Where(r => r.Id == reviewId && r.StudyPlace.IsPublic)
            .Select(r => new
            {
                IsOwn = r.UserId == userId,
                IsReported = r.Reports.Any(report => report.ReporterId == userId),
                Form = new ReviewReportFormViewModel
                {
                    ReviewId = r.Id,
                    StudyPlaceId = r.StudyPlaceId,
                    PlaceName = r.StudyPlace.Name,
                    ReviewRating = r.Rating,
                    ReviewComment = r.Comment
                }
            })
            .FirstOrDefaultAsync();

        if (review == null)
        {
            return (ReviewReportResult.ReviewNotFound, null);
        }

        var result = review.IsOwn ? ReviewReportResult.OwnReview
            : review.IsReported ? ReviewReportResult.AlreadyReported
            : ReviewReportResult.Success;

        return (result, review.Form);
    }

    public async Task<ReviewReportResult> CreateAsync(int reviewId, ReviewReportFormViewModel model, string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        var (result, _) = await CheckAsync(reviewId, userId);

        if (result != ReviewReportResult.Success)
        {
            return result;
        }

        await using var transaction = await context.Database.BeginTransactionAsync();

        // An update without a real change locks the review. Until the end it cannot be deleted, and another
        // report of it waits. Nothing else is locked, so this cannot wait for someone who waits for the review.
        // A place that became private in the meantime does not matter here, so only the earlier report is checked again.
        var lockedRows = await context.Reviews
            .Where(r => r.Id == reviewId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Rating, r => r.Rating));

        if (lockedRows == 0)
        {
            return ReviewReportResult.ReviewNotFound;
        }

        if (await IsReportedAsync(reviewId, userId))
        {
            return ReviewReportResult.AlreadyReported;
        }

        context.ReviewReports.Add(new ReviewReport
        {
            ReviewId = reviewId,
            ReporterId = userId,
            Reason = model.Reason!.Value,
            Details = model.Details,
            CreatedOnUtc = DateTime.UtcNow
        });

        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();

            // The unique index or the foreign key can still refuse the report. Any other failure is not hidden.
            if (await IsReportedAsync(reviewId, userId))
            {
                return ReviewReportResult.AlreadyReported;
            }

            if (!await context.Reviews.AnyAsync(r => r.Id == reviewId))
            {
                return ReviewReportResult.ReviewNotFound;
            }

            throw;
        }

        await transaction.CommitAsync();

        return ReviewReportResult.Success;
    }

    private async Task<bool> IsReportedAsync(int reviewId, string userId)
    {
        return await context.ReviewReports.AnyAsync(r => r.ReviewId == reviewId && r.ReporterId == userId);
    }
}
