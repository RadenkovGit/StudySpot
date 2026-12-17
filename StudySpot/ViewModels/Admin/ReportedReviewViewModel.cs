namespace StudySpot.ViewModels.Admin;

// A reported review with what the reports of it look like now. It names no author and no reporter.
public class ReportedReviewViewModel
{
    public int Id { get; set; }

    public int StudyPlaceId { get; set; }

    public string PlaceName { get; set; } = string.Empty;

    public int Rating { get; set; }

    public string Comment { get; set; } = string.Empty;

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public int ReportsCount { get; set; }

    // Reports only get higher numbers, so a new report always changes this one.
    public int LastReportId { get; set; }

    // The page of the list of reported reviews that the administrator came from.
    public int? ListPage { get; set; }

    // Together with the two above, it is what the administrator has seen. The confirmation forms send it back.
    public long ModifiedTicks => ModifiedOnUtc?.Ticks ?? 0;
}
