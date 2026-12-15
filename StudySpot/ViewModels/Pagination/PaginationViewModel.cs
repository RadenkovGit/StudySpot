namespace StudySpot.ViewModels.Pagination;

public class PaginationViewModel
{
    // A page outside the available ones is replaced by the closest valid page.
    public PaginationViewModel(int requestedPage, int pageSize, int totalItems)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        ArgumentOutOfRangeException.ThrowIfNegative(totalItems);

        PageSize = pageSize;
        TotalItems = totalItems;
        // An empty list still has one (empty) page. Written this way it cannot overflow.
        TotalPages = totalItems == 0 ? 1 : (totalItems - 1) / pageSize + 1;
        CurrentPage = Math.Clamp(requestedPage, 1, TotalPages);
    }

    public int CurrentPage { get; }

    public int PageSize { get; }

    public int TotalItems { get; }

    public int TotalPages { get; }

    public bool HasPreviousPage => CurrentPage > 1;

    public bool HasNextPage => CurrentPage < TotalPages;

    // How many records come before the current page.
    public int Skip => (CurrentPage - 1) * PageSize;

    // The action of the current controller that shows the list, and the part of its page that holds it.
    public string Action { get; set; } = "Index";

    public string? Fragment { get; set; }

    // The query parameters, such as filters, that the page links have to keep.
    public Dictionary<string, string> RouteValues { get; } = new();

    // Anything that is not a whole number means the first page.
    public static int ParsePage(string? page) => int.TryParse(page, out var number) ? number : 1;

    // The first, the last and the pages around the current one. A null stands for the skipped pages.
    public IReadOnlyList<int?> GetPageLinks()
    {
        var shown = new SortedSet<int> { 1, CurrentPage, TotalPages };

        if (HasPreviousPage)
        {
            shown.Add(CurrentPage - 1);
        }

        if (HasNextPage)
        {
            shown.Add(CurrentPage + 1);
        }

        var links = new List<int?>();
        var previous = 0;

        foreach (var page in shown)
        {
            // A single skipped page is shown, as an ellipsis would take the same space.
            if (page - previous == 2)
            {
                links.Add(page - 1);
            }
            else if (page - previous > 2)
            {
                links.Add(null);
            }

            links.Add(page);
            previous = page;
        }

        return links;
    }
}
