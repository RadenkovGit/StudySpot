using StudySpot.ViewModels.Reviews;

namespace StudySpot.Services;

// Public places can be reviewed by everyone except their owner, once per user.
public interface IReviewService
{
    // A null userId stands for an anonymous visitor. A place that is not public has no reviews.
    Task<PlaceReviewsViewModel> GetForPlaceAsync(int placeId, string? userId, int page);

    // Whether the user can review the place now. The name is null when the user cannot see the place.
    Task<(ReviewCreateResult Result, string? PlaceName)> CheckCreateAsync(int placeId, string userId);

    Task<ReviewCreateResult> CreateAsync(int placeId, ReviewFormViewModel model, string userId);

    // Null when the review does not exist or belongs to someone else.
    Task<ReviewEditViewModel?> GetOwnAsync(int id, string userId);

    // Both return the place of the review, or null when the user has no such review.
    Task<int?> UpdateAsync(ReviewEditViewModel model, string userId);

    Task<int?> DeleteAsync(int id, string userId);
}
