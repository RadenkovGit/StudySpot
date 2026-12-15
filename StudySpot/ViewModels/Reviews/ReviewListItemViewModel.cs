namespace StudySpot.ViewModels.Reviews;

// Says nothing about the author, except whether it is the current user.
public class ReviewListItemViewModel
{
    public int Rating { get; set; }

    public string Comment { get; set; } = string.Empty;

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public bool IsOwn { get; set; }
}
