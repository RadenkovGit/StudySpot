namespace StudySpot.ViewModels.Admin;

public class AdminDashboardViewModel
{
    public int UsersCount { get; set; }

    public int PublicPlacesCount => PlaceTypes.Sum(t => t.PublicPlacesCount);

    public int PrivatePlacesCount { get; set; }

    public int SessionsCount { get; set; }

    public int ReviewsCount { get; set; }

    public int FavoritesCount { get; set; }

    public int StudyGoalsCount { get; set; }

    public int PlaceTypesCount => PlaceTypes.Count;

    // All types, including those without a public place.
    public IReadOnlyList<PlaceTypeCountViewModel> PlaceTypes { get; set; } = new List<PlaceTypeCountViewModel>();
}
