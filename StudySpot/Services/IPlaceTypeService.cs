using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;

namespace StudySpot.Services;

// The management of the types by an administrator. The choices in the forms of the places
// come from IStudyPlaceService.
public interface IPlaceTypeService
{
    Task<PagedResult<PlaceTypeListItemViewModel>> GetPageAsync(int page);

    Task<PlaceTypeFormViewModel?> GetForEditAsync(int id);

    Task<PlaceTypeChangeResult> CreateAsync(PlaceTypeFormViewModel model);

    Task<PlaceTypeChangeResult> UpdateAsync(int id, PlaceTypeFormViewModel model);

    Task<PlaceTypeDeleteViewModel?> GetForDeleteAsync(int id);

    Task<PlaceTypeChangeResult> DeleteAsync(int id);
}
