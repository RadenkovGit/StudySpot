namespace StudySpot.Data.Entities;

public class Favorite
{
    public string UserId { get; set; } = null!;

    public ApplicationUser User { get; set; } = null!;

    public int StudyPlaceId { get; set; }

    public StudyPlace StudyPlace { get; set; } = null!;

    public DateTime CreatedOnUtc { get; set; }
}
