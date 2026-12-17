namespace StudySpot.ViewModels.Admin;

public class PlaceTypeListItemViewModel
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    // All study places of the type, private and ownerless ones included.
    public int PlacesCount { get; set; }
}
