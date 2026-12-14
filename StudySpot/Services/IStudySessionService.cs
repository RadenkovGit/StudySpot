using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudySessions;

namespace StudySpot.Services;

// Sessions are always personal. Places are the ones the user can see: public ones and their own.
public interface IStudySessionService
{
    Task<IReadOnlyList<PlaceOptionViewModel>> GetPlaceOptionsAsync(string userId);

    Task<bool> PlaceExistsAsync(int placeId, string userId);

    // Returns false when the user cannot see the place (any more).
    Task<bool> CreateAsync(StudySessionFormViewModel model, string userId);

    Task<string?> GetPlaceNameAsync(int placeId, string userId);

    Task<PagedResult<StudySessionListItemViewModel>> GetHistoryAsync(int? placeId, string userId, int page);

    Task<IReadOnlyList<StudySessionListItemViewModel>> GetRecentAsync(int count, string userId);

    Task<StudySessionListItemViewModel?> GetAsync(int id, string userId);

    Task<StudySessionEditViewModel?> GetForEditAsync(int id, string userId);

    Task<StudySessionChangeResult> UpdateAsync(StudySessionEditViewModel model, string userId);

    Task<bool> DeleteAsync(int id, string userId);
}
