using Microsoft.AspNetCore.Mvc;

namespace StudySpot.ViewModels.StudyPlaces;

// The query string of the list of places. Anything that is not understood keeps its default.
public class StudyPlaceFilter
{
    public static readonly IReadOnlyList<double> MinRatingOptions = new[] { 3.0, 4.0, 4.5 };

    public string? Search { get; set; }

    [FromQuery(Name = "typeId")]
    public int? PlaceTypeId { get; set; }

    [FromQuery(Name = "wifi")]
    public bool HasWifi { get; set; }

    [FromQuery(Name = "outlets")]
    public bool HasPowerOutlets { get; set; }

    // Only the options of MinRatingOptions are used. Compared with the average before it is rounded.
    public double? MinRating { get; set; }

    [FromQuery(Name = "mine")]
    public bool MineOnly { get; set; }

    [FromQuery(Name = "favorites")]
    public bool FavoritesOnly { get; set; }

    public PlaceSort Sort { get; set; }

    public bool HasFilters => !string.IsNullOrWhiteSpace(Search) || PlaceTypeId.HasValue || HasWifi
        || HasPowerOutlets || MinRating.HasValue || MineOnly || FavoritesOnly;

    // Replaces the values that are not offered by the form, so every filter has one valid meaning.
    public void Normalize(bool isAuthenticated)
    {
        Search = string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();

        if (MinRating.HasValue && !MinRatingOptions.Contains(MinRating.Value))
        {
            MinRating = null;
        }

        if (!Enum.IsDefined(Sort))
        {
            Sort = PlaceSort.NameAscending;
        }

        if (!isAuthenticated)
        {
            MineOnly = false;
            FavoritesOnly = false;
        }
    }
}
