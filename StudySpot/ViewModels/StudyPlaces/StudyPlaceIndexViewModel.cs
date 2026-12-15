using Microsoft.AspNetCore.Mvc.Rendering;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.ViewModels.StudyPlaces;

public class StudyPlaceIndexViewModel
{
    public StudyPlaceFilter Filter { get; set; } = new();

    public IEnumerable<SelectListItem> PlaceTypes { get; set; } = new List<SelectListItem>();

    public IReadOnlyList<StudyPlaceListItemViewModel> Places { get; set; } = new List<StudyPlaceListItemViewModel>();

    public PaginationViewModel Pagination { get; set; } = null!;
}
