using StudySpot.Services;
using StudySpot.ViewModels.StudyPlaces;
using StudySpot.ViewModels.StudySessions;

namespace StudySpot.Tests.Infrastructure;

// For the tests that are about something other than pagination and have fewer records than fit on one page.
public static class FirstPageExtensions
{
    public static async Task<IReadOnlyList<StudyPlaceListItemViewModel>> GetAllAsync(
        this IStudyPlaceService service, string? search, int? placeTypeId, string? userId)
        => (await service.GetPageAsync(new StudyPlaceFilter { Search = search, PlaceTypeId = placeTypeId }, userId, 1)).Items;

    public static async Task<IReadOnlyList<StudySessionListItemViewModel>> GetHistoryAsync(
        this IStudySessionService service, int? placeId, string userId)
        => (await service.GetHistoryAsync(new StudySessionFilter { PlaceId = placeId }, userId, 1)).Sessions;
}
