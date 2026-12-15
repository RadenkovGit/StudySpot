using StudySpot.ViewModels.Pagination;

namespace StudySpot.ViewModels.Reviews;

public class PlaceReviewsViewModel
{
    public int StudyPlaceId { get; set; }

    // Null when there are no reviews. Their number is in the pagination.
    public double? AverageRating { get; set; }

    public int? UserReviewId { get; set; }

    public bool CanReview { get; set; }

    public IReadOnlyList<ReviewListItemViewModel> Items { get; set; } = new List<ReviewListItemViewModel>();

    public PaginationViewModel Pagination { get; set; } = null!;
}
