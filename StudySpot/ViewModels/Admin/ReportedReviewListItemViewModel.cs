namespace StudySpot.ViewModels.Admin;

public class ReportedReviewListItemViewModel
{
    private const int PreviewLength = 100;

    public int Id { get; set; }

    public string PlaceName { get; set; } = string.Empty;

    public int Rating { get; set; }

    public string Comment { get; set; } = string.Empty;

    public int ReportsCount { get; set; }

    public DateTime LatestReportOnUtc { get; set; }

    // One line of the comment. A pair of UTF-16 characters is never cut in the middle.
    public string CommentPreview
    {
        get
        {
            var text = Comment.ReplaceLineEndings(" ");

            if (text.Length <= PreviewLength)
            {
                return text;
            }

            var length = char.IsHighSurrogate(text[PreviewLength - 1]) ? PreviewLength - 1 : PreviewLength;

            return text[..length].TrimEnd() + "…";
        }
    }
}
