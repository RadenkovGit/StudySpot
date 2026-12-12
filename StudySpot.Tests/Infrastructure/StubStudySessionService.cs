using StudySpot.Services;
using StudySpot.ViewModels.StudySessions;

namespace StudySpot.Tests.Infrastructure;

// Stands in for the database in the isolated controller tests. It knows a single place.
public sealed class StubStudySessionService : IStudySessionService
{
    public const int ExistingPlaceId = 1;

    public List<StudySessionFormViewModel> Created { get; } = new();

    public Task<IReadOnlyList<PlaceOptionViewModel>> GetPlaceOptionsAsync()
        => Task.FromResult<IReadOnlyList<PlaceOptionViewModel>>(
            new[] { new PlaceOptionViewModel { Id = ExistingPlaceId, Name = "Atrium" } });

    public Task<bool> PlaceExistsAsync(int placeId) => Task.FromResult(placeId == ExistingPlaceId);

    public Task CreateAsync(StudySessionFormViewModel model)
    {
        Created.Add(model);

        return Task.CompletedTask;
    }

    public Task<string?> GetPlaceNameAsync(int placeId) => throw new NotSupportedException();

    public Task<IReadOnlyList<StudySessionListItemViewModel>> GetHistoryAsync(int? placeId) => throw new NotSupportedException();

    public Task<IReadOnlyList<StudySessionListItemViewModel>> GetRecentAsync(int count) => throw new NotSupportedException();

    public Task<StudySessionListItemViewModel?> GetAsync(int id) => throw new NotSupportedException();

    public Task<bool> DeleteAsync(int id) => throw new NotSupportedException();
}
