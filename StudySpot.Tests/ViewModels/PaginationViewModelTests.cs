using StudySpot.ViewModels.Pagination;

namespace StudySpot.Tests.ViewModels;

[TestFixture]
[Category("Unit")]
public class PaginationViewModelTests
{
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(9, 1)]
    [TestCase(10, 1)]
    [TestCase(11, 2)]
    [TestCase(20, 2)]
    [TestCase(21, 3)]
    [TestCase(int.MaxValue, 214748365)]
    public void TotalPages_CountsAPartlyFilledPage(int totalItems, int expected)
    {
        var pagination = new PaginationViewModel(1, 10, totalItems);

        Assert.That(pagination.TotalPages, Is.EqualTo(expected));
    }

    [TestCase(int.MinValue, 1)]
    [TestCase(-1, 1)]
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(3, 3)]
    [TestCase(4, 3)]
    [TestCase(int.MaxValue, 3)]
    public void CurrentPage_IsKeptWithinTheAvailablePages(int requested, int expected)
    {
        var pagination = new PaginationViewModel(requested, 10, 25);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pagination.CurrentPage, Is.EqualTo(expected));
            Assert.That(pagination.Skip, Is.EqualTo((expected - 1) * 10));
        }
    }

    [TestCase(1, false, true)]
    [TestCase(2, true, true)]
    [TestCase(3, true, false)]
    public void PreviousAndNext_DependOnTheCurrentPage(int page, bool previous, bool next)
    {
        var pagination = new PaginationViewModel(page, 10, 25);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pagination.HasPreviousPage, Is.EqualTo(previous));
            Assert.That(pagination.HasNextPage, Is.EqualTo(next));
        }
    }

    [Test]
    public void EmptyList_HasOnePageAndNothingToSkip()
    {
        var pagination = new PaginationViewModel(5, 10, 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(pagination.TotalPages, Is.EqualTo(1));
            Assert.That(pagination.Skip, Is.Zero);
            Assert.That(pagination.HasPreviousPage, Is.False);
            Assert.That(pagination.HasNextPage, Is.False);
        }
    }

    [Test]
    public void LargestPossibleList_DoesNotOverflow()
    {
        var pagination = new PaginationViewModel(int.MaxValue, 1, int.MaxValue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pagination.CurrentPage, Is.EqualTo(int.MaxValue));
            Assert.That(pagination.Skip, Is.EqualTo(int.MaxValue - 1));
            Assert.That(pagination.GetPageLinks(), Is.EqualTo(new int?[] { 1, null, int.MaxValue - 1, int.MaxValue }));
        }
    }

    [TestCase(0, 10)]
    [TestCase(-1, 10)]
    [TestCase(10, -1)]
    public void Constructor_WithImpossibleSizes_Throws(int pageSize, int totalItems)
    {
        Assert.That(() => new PaginationViewModel(1, pageSize, totalItems), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [TestCase("3", 3)]
    [TestCase("-2", -2)]
    [TestCase(null, 1)]
    [TestCase("", 1)]
    [TestCase("abc", 1)]
    [TestCase("2.5", 1)]
    [TestCase("99999999999999999999", 1)]
    public void ParsePage_TreatsAnythingButAWholeNumberAsTheFirstPage(string? page, int expected)
    {
        Assert.That(PaginationViewModel.ParsePage(page), Is.EqualTo(expected));
    }

    // Zero stands for the ellipsis.
    [TestCase(1, 1, new[] { 1 })]
    [TestCase(1, 3, new[] { 1, 2, 3 })]
    [TestCase(1, 20, new[] { 1, 2, 0, 20 })]
    [TestCase(3, 20, new[] { 1, 2, 3, 4, 0, 20 })]
    [TestCase(4, 20, new[] { 1, 2, 3, 4, 5, 0, 20 })]
    [TestCase(10, 20, new[] { 1, 0, 9, 10, 11, 0, 20 })]
    [TestCase(17, 20, new[] { 1, 0, 16, 17, 18, 19, 20 })]
    [TestCase(20, 20, new[] { 1, 0, 19, 20 })]
    [TestCase(500, 1000, new[] { 1, 0, 499, 500, 501, 0, 1000 })]
    public void GetPageLinks_ShowsTheEndsAndTheNeighbours(int current, int totalPages, int[] expected)
    {
        var pagination = new PaginationViewModel(current, 1, totalPages);

        var links = pagination.GetPageLinks().Select(page => page ?? 0);

        Assert.That(links, Is.EqualTo(expected));
    }
}
