using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.Data.Entities;

public class StudyPlace
{
    public int Id { get; set; }

    [Required]
    [MaxLength(PlaceNameMaxLength)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(PlaceLocationMaxLength)]
    public string Location { get; set; } = string.Empty;

    [MaxLength(PlaceNotesMaxLength)]
    public string? Notes { get; set; }

    public bool HasWifi { get; set; }

    public bool HasPowerOutlets { get; set; }

    public int PlaceTypeId { get; set; }

    public PlaceType PlaceType { get; set; } = null!;

    public bool IsPublic { get; set; }

    // Null only for the sample places and for records from before user accounts existed.
    public string? OwnerId { get; set; }

    public ApplicationUser? Owner { get; set; }

    public ICollection<StudySession> StudySessions { get; set; } = new List<StudySession>();

    public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();

    public ICollection<Review> Reviews { get; set; } = new List<Review>();
}
