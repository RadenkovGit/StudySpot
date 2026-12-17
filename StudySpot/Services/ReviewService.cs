using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.Reviews;
using static StudySpot.Common.PaginationConstants;

namespace StudySpot.Services;

public class ReviewService : IReviewService
{
    private readonly StudySpotDbContext context;

    public ReviewService(StudySpotDbContext context)
    {
        this.context = context;
    }

    public async Task<PlaceReviewsViewModel> GetForPlaceAsync(int placeId, string? userId, int page)
    {
        var query = context.Reviews
            .AsNoTracking()
            .Where(r => r.StudyPlaceId == placeId && r.StudyPlace.IsPublic);

        var pagination = new PaginationViewModel(page, PageSize, await query.CountAsync());

        var reviews = await query
            .OrderByDescending(r => r.CreatedOnUtc)
            .ThenByDescending(r => r.Id)
            .Skip(pagination.Skip)
            .Take(pagination.PageSize)
            .Select(r => new ReviewListItemViewModel
            {
                Id = r.Id,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedOnUtc = r.CreatedOnUtc,
                ModifiedOnUtc = r.ModifiedOnUtc,
                IsOwn = r.UserId == userId,
                IsReported = r.Reports.Any(report => report.ReporterId == userId)
            })
            .ToListAsync();

        var model = new PlaceReviewsViewModel
        {
            StudyPlaceId = placeId,
            AverageRating = await query.AverageAsync(r => (double?)r.Rating),
            Items = reviews,
            Pagination = pagination
        };

        if (userId != null)
        {
            model.UserReviewId = await query
                .Where(r => r.UserId == userId)
                .Select(r => (int?)r.Id)
                .FirstOrDefaultAsync();
            model.CanReview = (await CheckCreateAsync(placeId, userId)).Result == ReviewCreateResult.Success;
        }

        return model;
    }

    public async Task<(ReviewCreateResult Result, string? PlaceName)> CheckCreateAsync(int placeId, string userId)
    {
        var place = await context.StudyPlaces
            .AsNoTracking()
            .VisibleTo(userId)
            .Where(p => p.Id == placeId)
            .Select(p => new
            {
                p.Name,
                IsOwn = p.OwnerId == userId,
                IsReviewed = p.Reviews.Any(r => r.UserId == userId)
            })
            .FirstOrDefaultAsync();

        if (place == null)
        {
            return (ReviewCreateResult.PlaceNotFound, null);
        }

        // A visible place of someone else is always a public one.
        var result = place.IsOwn ? ReviewCreateResult.OwnPlace
            : place.IsReviewed ? ReviewCreateResult.AlreadyReviewed
            : ReviewCreateResult.Success;

        return (result, place.Name);
    }

    public async Task<ReviewCreateResult> CreateAsync(int placeId, ReviewFormViewModel model, string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        await using var transaction = await context.Database.BeginTransactionAsync();

        // An update without a real change locks the place. Until the end it cannot be hidden or deleted,
        // and another request cannot add a second review of the same user.
        var lockedRows = await context.StudyPlaces
            .VisibleTo(userId)
            .Where(p => p.Id == placeId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.IsPublic, p => p.IsPublic));

        if (lockedRows == 0)
        {
            return ReviewCreateResult.PlaceNotFound;
        }

        var (result, _) = await CheckCreateAsync(placeId, userId);

        if (result != ReviewCreateResult.Success)
        {
            return result;
        }

        context.Reviews.Add(new Review
        {
            StudyPlaceId = placeId,
            UserId = userId,
            Rating = model.Rating!.Value,
            Comment = model.Comment,
            CreatedOnUtc = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        return ReviewCreateResult.Success;
    }

    public async Task<ReviewEditViewModel?> GetOwnAsync(int id, string userId)
    {
        return await context.Reviews
            .AsNoTracking()
            .OwnedBy(userId)
            .Where(r => r.Id == id)
            .Select(r => new ReviewEditViewModel
            {
                Id = r.Id,
                StudyPlaceId = r.StudyPlaceId,
                PlaceName = r.StudyPlace.Name,
                Rating = r.Rating,
                Comment = r.Comment
            })
            .FirstOrDefaultAsync();
    }

    public async Task<int?> UpdateAsync(ReviewEditViewModel model, string userId)
    {
        var review = context.Reviews.OwnedBy(userId).Where(r => r.Id == model.Id);
        var placeId = await review.Select(r => (int?)r.StudyPlaceId).FirstOrDefaultAsync();
        var rating = model.Rating!.Value;

        // The author and the place are not among the updated columns, so a review never moves.
        var updatedRows = await review.ExecuteUpdateAsync(setters => setters
            .SetProperty(r => r.Rating, rating)
            .SetProperty(r => r.Comment, model.Comment)
            .SetProperty(r => r.ModifiedOnUtc, DateTime.UtcNow));

        return updatedRows > 0 ? placeId : null;
    }

    public async Task<int?> DeleteAsync(int id, string userId)
    {
        var review = context.Reviews.OwnedBy(userId).Where(r => r.Id == id);
        var placeId = await review.Select(r => (int?)r.StudyPlaceId).FirstOrDefaultAsync();
        var deletedRows = await review.ExecuteDeleteAsync();

        return deletedRows > 0 ? placeId : null;
    }
}
