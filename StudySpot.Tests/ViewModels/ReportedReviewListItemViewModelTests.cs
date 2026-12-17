using StudySpot.ViewModels.Admin;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class ReportedReviewListItemViewModelTests
{
    [Test]
    public void CommentPreview_OfAShortComment_IsTheComment()
    {
        var comment = new string('a', 100);

        Assert.That(Preview(comment), Is.EqualTo(comment));
    }

    [Test]
    public void CommentPreview_OfALongComment_IsCutAfterOneHundredCharacters()
    {
        Assert.That(Preview(new string('a', 101)), Is.EqualTo(new string('a', 100) + "…"));
        Assert.That(Preview(new string('a', 500)), Is.EqualTo(new string('a', 100) + "…"));
    }

    [Test]
    public void CommentPreview_PutsEverythingOnOneLine()
    {
        Assert.That(Preview("First line.\r\nSecond line.\nThird."), Is.EqualTo("First line. Second line. Third."));
    }

    [Test]
    public void CommentPreview_NeverCutsACharacterMadeOfTwoParts()
    {
        // The emoji takes two UTF-16 characters and the cut would fall between them.
        var comment = new string('a', 99) + "😀" + "tail";

        var preview = Preview(comment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(preview, Is.EqualTo(new string('a', 99) + "…"));
            Assert.That(char.IsHighSurrogate(preview[^2]), Is.False);
        }
    }

    [Test]
    public void CommentPreview_KeepsAnEmojiThatFitsCompletely()
    {
        var comment = new string('a', 98) + "😀" + "tail";

        Assert.That(Preview(comment), Is.EqualTo(new string('a', 98) + "😀…"));
    }

    private static string Preview(string comment) => new ReportedReviewListItemViewModel { Comment = comment }.CommentPreview;
}
