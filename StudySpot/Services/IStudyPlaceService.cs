using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyPlaces;

namespace StudySpot.Services;

// A null userId stands for an anonymous visitor, who can only see public places
// and has no places or favorites of their own.
public interface IStudyPlaceService
{
    Task<PagedResult<StudyPlaceListItemViewModel>> GetPageAsync(StudyPlaceFilter filter, string? userId, int page);

    Task<StudyPlaceDetailsViewModel?> GetDetailsAsync(int id, string? userId);

    Task<IReadOnlyList<PlaceTypeOptionViewModel>> GetPlaceTypesAsync();

    Task<bool> PlaceTypeExistsAsync(int placeTypeId);

    Task<int?> CreateAsync(StudyPlaceFormViewModel model, string userId);

    Task<bool> IsOwnerAsync(int id, string userId);

    Task<StudyPlaceEditViewModel?> GetForEditAsync(int id, string userId);

    Task<StudyPlaceChangeResult> UpdateAsync(StudyPlaceEditViewModel model, string userId);

    Task<StudyPlaceDeleteViewModel?> GetForDeleteAsync(int id, string userId);

    Task<StudyPlaceChangeResult> DeleteAsync(int id, string userId);
}
