using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

// The application does not let a place with sessions of others become private, so such records
// can only be made directly in the database. Even then the name must not reach the other user.
[TestFixture]
[Category("Database")]
public class PrivatePlaceSessionTests
{
    private static readonly DateOnly SessionDate = new(2026, 3, 10);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudySessionService service = null!;

    private StudyPlace hiddenPlace = null!;
    private StudyPlace legacyPlace = null!;
    private StudyPlace publicPlace = null!;
    private StudyPlace ownPlace = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudySessionService(context);

        hiddenPlace = database.AddPlace("Secret attic", ownerId: UserB);
        legacyPlace = database.AddPlace("Old cellar", ownerId: null);
        publicPlace = database.AddPlace("Library of B", ownerId: UserB, isPublic: true);
        ownPlace = database.AddPlace("My desk");
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task History_KeepsTheSessionsButNotTheNamesOfHiddenPlaces()
    {
        AddSessionAt(hiddenPlace, 0, 60);
        AddSessionAt(legacyPlace, 1, 30);
        AddSessionAt(publicPlace, 2, 20);
        AddSessionAt(ownPlace, 3, 10);

        var history = await service.GetHistoryAsync(new StudySessionFilter(), UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history.TotalSessions, Is.EqualTo(4));
            Assert.That(history.TotalMinutes, Is.EqualTo(120));
            Assert.That(history.Sessions.Select(s => s.PlaceName), Is.EqualTo(new[] { "My desk", "Library of B", null, null }));
            Assert.That(history.Sessions.Select(s => s.DurationMinutes), Is.EqualTo(new[] { 10, 20, 30, 60 }));
        }
    }

    [TestCase(SessionSort.OldestFirst, new[] { 60, 30, 20 })]
    [TestCase(SessionSort.LongestDuration, new[] { 60, 30, 20 })]
    [TestCase(SessionSort.ShortestDuration, new[] { 20, 30, 60 })]
    public async Task History_IsStillSortedAsChosen(SessionSort sort, int[] durations)
    {
        AddSessionAt(hiddenPlace, 0, 60);
        AddSessionAt(legacyPlace, 1, 30);
        AddSessionAt(ownPlace, 2, 20);

        var history = await service.GetHistoryAsync(new StudySessionFilter { Sort = sort }, UserA, 1);

        Assert.That(history.Sessions.Select(s => s.DurationMinutes), Is.EqualTo(durations));
    }

    [Test]
    public async Task RecentAndSingleSessions_DoNotNameHiddenPlaces()
    {
        var hidden = AddSessionAt(hiddenPlace, 0, 60);
        var visible = AddSessionAt(publicPlace, 1, 20);

        var recent = await service.GetRecentAsync(5, UserA);
        var single = await service.GetAsync(hidden.Id, UserA);
        var named = await service.GetAsync(visible.Id, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(recent.Select(s => s.PlaceName), Is.EqualTo(new[] { "Library of B", null }));
            Assert.That(single!.PlaceName, Is.Null);
            Assert.That(single.DurationMinutes, Is.EqualTo(60));
            Assert.That(named!.PlaceName, Is.EqualTo("Library of B"));
        }
    }

    [Test]
    public async Task TheNames_AreReadInTheSameQueries()
    {
        for (var day = 0; day < 8; day++)
        {
            AddSessionAt(day % 2 == 0 ? hiddenPlace : publicPlace, day, 30);
        }

        var counter = new QueryCounter();
        using var counted = database.CreateContext(counter);
        var countedService = new StudySessionService(counted);

        await countedService.GetHistoryAsync(new StudySessionFilter(), UserA, 1);
        var history = counter.Count;

        counter.Commands.Clear();
        await countedService.GetRecentAsync(5, UserA);

        using (Assert.EnterMultipleScope())
        {
            // The totals and the page.
            Assert.That(history, Is.EqualTo(2));
            Assert.That(counter.Count, Is.EqualTo(1));
        }
    }

    private StudySession AddSessionAt(StudyPlace place, int day, int minutes)
        => database.AddSession(place.Id, SessionDate.AddDays(day), minutes);
}
