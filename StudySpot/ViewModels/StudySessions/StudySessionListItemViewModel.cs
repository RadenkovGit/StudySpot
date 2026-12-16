using StudySpot.Common;

namespace StudySpot.ViewModels.StudySessions;

public class StudySessionListItemViewModel
{
    public int Id { get; set; }

    public int StudyPlaceId { get; set; }

    // Null when the user can no longer see the place.
    public string? PlaceName { get; set; }

    public DateOnly Date { get; set; }

    public int DurationMinutes { get; set; }

    public string? Notes { get; set; }

    public string Duration => DurationText.Format(DurationMinutes);
}
