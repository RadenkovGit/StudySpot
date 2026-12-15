namespace StudySpot.ViewModels.StudyPlaces;

public class StudyPlaceListItemViewModel
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Location { get; set; } = string.Empty;

    public string PlaceTypeName { get; set; } = string.Empty;

    public bool HasWifi { get; set; }

    public bool HasPowerOutlets { get; set; }

    public bool IsPublic { get; set; }

    // Filled for the list of places only.
    public int ReviewsCount { get; set; }

    public double? AverageRating { get; set; }
}
