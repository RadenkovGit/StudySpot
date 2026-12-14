using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyPlaces;

namespace StudySpot.Services;

// Favorites are personal. Any place the user can see can be one of them.
public interface IFavoriteService
{
    // Returns false when the user cannot see the place. Adding a favorite again changes nothing.
    Task<bool> AddAsync(int placeId, string userId);

    // Removing a place that is not a favorite changes nothing.
    Task RemoveAsync(int placeId, string userId);

    Task<bool> IsFavoriteAsync(int placeId, string userId);

    Task<PagedResult<StudyPlaceListItemViewModel>> GetPageAsync(string userId, int page);
}
