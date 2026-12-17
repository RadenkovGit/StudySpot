namespace StudySpot.ViewModels.Admin;

public class PlaceTypeDeleteViewModel
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int PlacesCount { get; set; }

    public bool IsLastType { get; set; }

    public bool CanDelete => PlacesCount == 0 && !IsLastType;
}
