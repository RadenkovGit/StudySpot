using StudySpot.ViewModels.Reviews;

namespace StudySpot.ViewModels.StudyPlaces;

public class StudyPlaceDetailsViewModel
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public string PlaceTypeName { get; set; } = string.Empty;

    public bool HasWifi { get; set; }

    public bool HasPowerOutlets { get; set; }

    public bool IsPublic { get; set; }

    public bool IsOwner { get; set; }

    public bool IsFavorite { get; set; }

    // Only the sessions of the current user.
    public int SessionsCount { get; set; }

    public int TotalMinutes { get; set; }

    // Null for a private place, which cannot be reviewed.
    public PlaceReviewsViewModel? Reviews { get; set; }
}
