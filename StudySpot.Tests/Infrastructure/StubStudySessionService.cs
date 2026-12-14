using StudySpot.Services;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudySessions;

namespace StudySpot.Tests.Infrastructure;

// Stands in for the database in the isolated controller tests. It knows a single place and a single session.
public sealed class StubStudySessionService : IStudySessionService
{
    public const int ExistingPlaceId = 1;
    public const int ExistingSessionId = 7;

    public List<StudySessionFormViewModel> Created { get; } = new();

    public string? CreatedFor { get; private set; }

    // Simulates a place that is hidden or deleted between the check and the insert.
    public bool PlaceDisappears { get; set; }

    public Task<IReadOnlyList<PlaceOptionViewModel>> GetPlaceOptionsAsync(string userId)
        => Task.FromResult<IReadOnlyList<PlaceOptionViewModel>>(
            new[] { new PlaceOptionViewModel { Id = ExistingPlaceId, Name = "Atrium" } });

    public Task<bool> PlaceExistsAsync(int placeId, string userId) => Task.FromResult(placeId == ExistingPlaceId);

    public Task<bool> CreateAsync(StudySessionFormViewModel model, string userId)
    {
        if (PlaceDisappears)
        {
            return Task.FromResult(false);
        }

        Created.Add(model);
        CreatedFor = userId;

        return Task.FromResult(true);
    }

    public Task<string?> GetPlaceNameAsync(int placeId, string userId) => throw new NotSupportedException();

    public Task<PagedResult<StudySessionListItemViewModel>> GetHistoryAsync(int? placeId, string userId, int page) => throw new NotSupportedException();

    public Task<IReadOnlyList<StudySessionListItemViewModel>> GetRecentAsync(int count, string userId) => throw new NotSupportedException();

    public Task<StudySessionListItemViewModel?> GetAsync(int id, string userId)
        => Task.FromResult(id == ExistingSessionId ? new StudySessionListItemViewModel { Id = id } : null);

    public Task<StudySessionEditViewModel?> GetForEditAsync(int id, string userId) => throw new NotSupportedException();

    public List<StudySessionEditViewModel> Updated { get; } = new();

    public StudySessionChangeResult UpdateResult { get; set; } = StudySessionChangeResult.Success;

    public Task<StudySessionChangeResult> UpdateAsync(StudySessionEditViewModel model, string userId)
    {
        Updated.Add(model);

        return Task.FromResult(UpdateResult);
    }

    public Task<bool> DeleteAsync(int id, string userId) => throw new NotSupportedException();
}
