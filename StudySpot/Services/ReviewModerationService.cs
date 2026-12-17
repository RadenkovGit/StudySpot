using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;
using static StudySpot.Common.PaginationConstants;

namespace StudySpot.Services;

public class ReviewModerationService : IReviewModerationService
{
    private readonly StudySpotDbContext context;

    public ReviewModerationService(StudySpotDbContext context)
    {
        this.context = context;
    }

    // Only the reviews of public places are moderated. Anything else could show the name of a private place.
    private IQueryable<Review> ReportedReviews()
        => context.Reviews.Where(r => r.StudyPlace.IsPublic && r.Reports.Any());

    public async Task<PagedResult<ReportedReviewListItemViewModel>> GetPageAsync(int page)
    {
        var reported = ReportedReviews().AsNoTracking();

        var pagination = new PaginationViewModel(page, PageSize, await reported.CountAsync());

        var reviews = await reported
            .OrderByDescending(r => r.Reports.Max(report => report.CreatedOnUtc))
            .ThenByDescending(r => r.Id)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(r => new ReportedReviewListItemViewModel
            {
                Id = r.Id,
                PlaceName = r.StudyPlace.Name,
                Rating = r.Rating,
                Comment = r.Comment,
                ReportsCount = r.Reports.Count,
                LatestReportOnUtc = r.Reports.Max(report => report.CreatedOnUtc)
            })
            .ToListAsync();

        return new PagedResult<ReportedReviewListItemViewModel>(reviews, pagination);
    }

    public async Task<ReportedReviewViewModel?> GetAsync(int id)
    {
        return await ReportedReviews()
            .AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new ReportedReviewViewModel
            {
                Id = r.Id,
                StudyPlaceId = r.StudyPlaceId,
                PlaceName = r.StudyPlace.Name,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedOnUtc = r.CreatedOnUtc,
                ModifiedOnUtc = r.ModifiedOnUtc,
                ReportsCount = r.Reports.Count,
                LastReportId = r.Reports.Max(report => report.Id)
            })
            .FirstOrDefaultAsync();
    }

    public async Task<ReportedReviewDetailsViewModel?> GetDetailsAsync(int id, int reportsPage)
    {
        var review = await GetAsync(id);

        if (review == null)
        {
            return null;
        }

        var reports = context.ReviewReports
            .AsNoTracking()
            .Where(r => r.ReviewId == id);

        var pagination = new PaginationViewModel(reportsPage, PageSize, review.ReportsCount);

        var items = await reports
            .OrderByDescending(r => r.CreatedOnUtc)
            .ThenByDescending(r => r.Id)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(r => new ReviewReportItemViewModel
            {
                Reason = r.Reason,
                Details = r.Details,
                CreatedOnUtc = r.CreatedOnUtc
            })
            .ToListAsync();

        var modifiedOnUtc = review.ModifiedOnUtc;

        return new ReportedReviewDetailsViewModel
        {
            Review = review,
            Reports = new PagedResult<ReviewReportItemViewModel>(items, pagination),
            HasReportsBeforeEdit = modifiedOnUtc != null
                && await reports.AnyAsync(r => r.CreatedOnUtc < modifiedOnUtc)
        };
    }

    public async Task<ReviewModerationResult> DismissAsync(int id, ReviewModerationCheckViewModel seen)
    {
        if (!await ReportedReviews().AnyAsync(r => r.Id == id))
        {
            return ReviewModerationResult.NotFound;
        }

        await using var transaction = await context.Database.BeginTransactionAsync();

        var result = await LockAndCheckAsync(id, seen);

        if (result != ReviewModerationResult.Success)
        {
            return result;
        }

        await context.ReviewReports.Where(r => r.ReviewId == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        return ReviewModerationResult.Success;
    }

    public async Task<ReviewModerationResult> DeleteAsync(int id, ReviewModerationCheckViewModel seen)
    {
        if (!await ReportedReviews().AnyAsync(r => r.Id == id))
        {
            return ReviewModerationResult.NotFound;
        }

        await using var transaction = await context.Database.BeginTransactionAsync();

        var result = await LockAndCheckAsync(id, seen);

        if (result != ReviewModerationResult.Success)
        {
            return result;
        }

        // The reports of the review are deleted with it by the database.
        await context.Reviews.Where(r => r.Id == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        return ReviewModerationResult.Success;
    }

    // As in ReviewReportService, an update without a real change locks the review and nothing else.
    // Until the end it cannot be edited or deleted by its author and nobody can add a report to it.
    // A report that is already on its way waits and is added after this one, so it is never lost.
    // After the lock only the review and its reports are read, never the place, so the place is
    // never locked after the review. The place is checked before the transaction.
    private async Task<ReviewModerationResult> LockAndCheckAsync(int id, ReviewModerationCheckViewModel seen)
    {
        var lockedRows = await context.Reviews
            .Where(r => r.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.Rating, r => r.Rating));

        if (lockedRows == 0)
        {
            return ReviewModerationResult.NotFound;
        }

        var current = await context.Reviews
            .AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new
            {
                r.ModifiedOnUtc,
                ReportsCount = r.Reports.Count,
                LastReportId = r.Reports.Max(report => (int?)report.Id)
            })
            .FirstAsync();

        if (current.ReportsCount == 0)
        {
            return ReviewModerationResult.NotFound;
        }

        var isSame = seen.IsSame(current.ReportsCount, current.LastReportId!.Value, current.ModifiedOnUtc?.Ticks ?? 0);

        return isSame ? ReviewModerationResult.Success : ReviewModerationResult.Changed;
    }
}
