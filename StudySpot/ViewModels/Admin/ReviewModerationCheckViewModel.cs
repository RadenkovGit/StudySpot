namespace StudySpot.ViewModels.Admin;

// What the administrator saw on the details page. It is carried to the confirmation page and back with
// the form. If the review or its reports are different at any step, nothing is changed and the
// administrator looks at the details again. Values that are missing or invalid are never the same:
// a reported review has at least one report, so a count or a number of zero matches nothing, and the
// time of the last edit stays null, because zero is the real value of a review that was never edited.
public class ReviewModerationCheckViewModel
{
    public int SeenReportsCount { get; set; }

    public int SeenLastReportId { get; set; }

    public long? SeenModifiedTicks { get; set; }

    public bool IsSame(int reportsCount, int lastReportId, long modifiedTicks)
        => SeenReportsCount == reportsCount && SeenLastReportId == lastReportId && SeenModifiedTicks == modifiedTicks;
}
