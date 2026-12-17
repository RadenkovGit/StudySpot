namespace StudySpot.ViewModels.Reviews;

// Says nothing about the author, except whether it is the current user. The reports of others are not told either.
public class ReviewListItemViewModel
{
    public int Id { get; set; }

    public int Rating { get; set; }

    public string Comment { get; set; } = string.Empty;

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public bool IsOwn { get; set; }

    public bool IsReported { get; set; }
}
