namespace StudySpot.ViewModels.Pagination;

// One page of records together with its position in the whole list.
public record PagedResult<T>(IReadOnlyList<T> Items, PaginationViewModel Pagination);
