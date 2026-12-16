using Microsoft.AspNetCore.Mvc.Rendering;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.ViewModels.StudySessions;

public class StudySessionHistoryViewModel
{
    public StudySessionFilter Filter { get; set; } = new();

    // Set when the history is limited to a single place.
    public string? PlaceName { get; set; }

    public IReadOnlyList<SelectListItem> Places { get; set; } = new List<SelectListItem>();

    public string MinDate { get; set; } = string.Empty;

    public string MaxDate { get; set; } = string.Empty;

    public IReadOnlyList<StudySessionListItemViewModel> Sessions { get; set; } = new List<StudySessionListItemViewModel>();

    public PaginationViewModel Pagination { get; set; } = null!;

    // Across all pages of the matching sessions.
    public int TotalSessions { get; set; }

    public long TotalMinutes { get; set; }

    // False only when the user has not recorded any sessions at all, whatever the filters are.
    public bool HasSessions { get; set; }

    public string TotalDuration => FormatDuration(TotalMinutes);

    public static string FormatDuration(long minutes)
    {
        var hours = minutes / 60;
        var rest = minutes % 60;

        return hours == 0 ? $"{rest} min" : rest == 0 ? $"{hours} h" : $"{hours} h {rest} min";
    }
}
