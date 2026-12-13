using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Common.ValidationConstants;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class StudySessionServiceTests
{
    private static readonly DateOnly Monday = new(2026, 3, 9);
    private static readonly DateOnly Tuesday = new(2026, 3, 10);
    private static readonly DateOnly Wednesday = new(2026, 3, 11);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudySessionService service = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudySessionService(context);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task GetPlaceOptionsAsync_ReturnsPlacesOrderedByNameThenId()
    {
        database.AddPlace("Zebra Lounge", id: 10);
        database.AddPlace("Atrium", id: 30);
        database.AddPlace("Atrium", id: 20);

        var options = await service.GetPlaceOptionsAsync(UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.Select(o => o.Id), Is.EqualTo(new[] { 20, 30, 10 }));
            Assert.That(options.Select(o => o.Name), Is.EqualTo(new[] { "Atrium", "Atrium", "Zebra Lounge" }));
        }
    }

    [Test]
    public async Task GetPlaceOptionsAsync_WhenThereAreNoPlaces_ReturnsEmptyList()
    {
        var options = await service.GetPlaceOptionsAsync(UserA);

        Assert.That(options, Is.Empty);
    }

    [Test]
    public async Task PlaceExistsAsync_ReportsWhetherThePlaceExists()
    {
        var place = database.AddPlace("Atrium");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.PlaceExistsAsync(place.Id, UserA), Is.True);
            Assert.That(await service.PlaceExistsAsync(place.Id + 1, UserA), Is.False);
        }
    }

    [Test]
    public async Task GetPlaceNameAsync_ReturnsTheNameOrNull()
    {
        var place = database.AddPlace("Atrium");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.GetPlaceNameAsync(place.Id, UserA), Is.EqualTo("Atrium"));
            Assert.That(await service.GetPlaceNameAsync(place.Id + 1, UserA), Is.Null);
        }
    }

    [TestCase("Chapter 4")]
    [TestCase(null)]
    public async Task CreateAsync_SavesTheSession(string? notes)
    {
        var place = database.AddPlace("Atrium");
        var model = new StudySessionFormViewModel
        {
            StudyPlaceId = place.Id,
            Date = Tuesday,
            DurationMinutes = 90,
            Notes = notes
        };

        await service.CreateAsync(model, UserA);

        await using var verification = database.CreateContext();
        var saved = await verification.StudySessions.SingleAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved.StudyPlaceId, Is.EqualTo(place.Id));
            Assert.That(saved.Date, Is.EqualTo(Tuesday));
            Assert.That(saved.DurationMinutes, Is.EqualTo(90));
            Assert.That(saved.Notes, Is.EqualTo(notes));
        }
    }

    [Test]
    public async Task CreateAsync_ForMissingPlace_ReturnsFalseAndSavesNothing()
    {
        var model = new StudySessionFormViewModel { StudyPlaceId = 999, Date = Tuesday, DurationMinutes = 60 };

        var created = await service.CreateAsync(model, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Is.False);
            Assert.That(await verification.StudySessions.AnyAsync(), Is.False);
        }
    }

    [TestCase(SessionMinDurationMinutes)]
    [TestCase(SessionMaxDurationMinutes)]
    public async Task CreateAsync_WithDurationAtTheLimit_SavesTheSession(int minutes)
    {
        var place = database.AddPlace("Atrium");
        var model = new StudySessionFormViewModel { StudyPlaceId = place.Id, Date = Tuesday, DurationMinutes = minutes };

        await service.CreateAsync(model, UserA);

        await using var verification = database.CreateContext();
        Assert.That((await verification.StudySessions.SingleAsync()).DurationMinutes, Is.EqualTo(minutes));
    }

    [TestCase(SessionMinDurationMinutes - 1)]
    [TestCase(SessionMaxDurationMinutes + 1)]
    public void CreateAsync_WithDurationOutsideTheLimits_IsRejectedByTheDatabase(int minutes)
    {
        var place = database.AddPlace("Atrium");
        var model = new StudySessionFormViewModel { StudyPlaceId = place.Id, Date = Tuesday, DurationMinutes = minutes };

        Assert.That(async () => await service.CreateAsync(model, UserA), Throws.TypeOf<DbUpdateException>());
    }

    [Test]
    public async Task GetHistoryAsync_WithoutPlace_ReturnsAllSessionsNewestFirst()
    {
        var atrium = database.AddPlace("Atrium");
        var beanBar = database.AddPlace("Bean Bar");
        var oldest = database.AddSession(atrium.Id, Monday);
        var newest = database.AddSession(beanBar.Id, Wednesday);
        var middle = database.AddSession(atrium.Id, Tuesday);

        var history = await service.GetHistoryAsync(null, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history.Select(s => s.Id), Is.EqualTo(new[] { newest.Id, middle.Id, oldest.Id }));
            Assert.That(history.Select(s => s.PlaceName), Is.EqualTo(new[] { "Bean Bar", "Atrium", "Atrium" }));
        }
    }

    [Test]
    public async Task GetHistoryAsync_ForSessionsOnTheSameDate_PutsTheHigherIdFirst()
    {
        var place = database.AddPlace("Atrium");
        database.AddSession(place.Id, Tuesday, id: 20);
        database.AddSession(place.Id, Tuesday, id: 30);
        database.AddSession(place.Id, Tuesday, id: 10);

        var history = await service.GetHistoryAsync(null, UserA);

        Assert.That(history.Select(s => s.Id), Is.EqualTo(new[] { 30, 20, 10 }));
    }

    [Test]
    public async Task GetHistoryAsync_ForPlace_ReturnsOnlyItsSessions()
    {
        var atrium = database.AddPlace("Atrium");
        var beanBar = database.AddPlace("Bean Bar");
        var older = database.AddSession(atrium.Id, Monday);
        database.AddSession(beanBar.Id, Tuesday);
        var newer = database.AddSession(atrium.Id, Wednesday);

        var history = await service.GetHistoryAsync(atrium.Id, UserA);

        Assert.That(history.Select(s => s.Id), Is.EqualTo(new[] { newer.Id, older.Id }));
    }

    [Test]
    public async Task GetHistoryAsync_ForPlaceWithoutSessions_ReturnsEmptyList()
    {
        var atrium = database.AddPlace("Atrium");
        var beanBar = database.AddPlace("Bean Bar");
        database.AddSession(beanBar.Id, Monday);

        var history = await service.GetHistoryAsync(atrium.Id, UserA);

        Assert.That(history, Is.Empty);
    }

    [Test]
    public async Task GetRecentAsync_ReturnsNoMoreThanTheRequestedNumberOfNewestSessions()
    {
        var place = database.AddPlace("Atrium");
        database.AddSession(place.Id, Monday, id: 1);
        database.AddSession(place.Id, Wednesday, id: 2);
        database.AddSession(place.Id, Tuesday, id: 3);
        database.AddSession(place.Id, Tuesday, id: 4);

        var recent = await service.GetRecentAsync(2, UserA);

        // Of the two sessions on Tuesday only the one with the higher id still fits.
        Assert.That(recent.Select(s => s.Id), Is.EqualTo(new[] { 2, 4 }));
    }

    [Test]
    public async Task GetRecentAsync_WithFewerSessionsThanRequested_ReturnsAll()
    {
        var place = database.AddPlace("Atrium");
        database.AddSession(place.Id, Monday, id: 1);
        database.AddSession(place.Id, Tuesday, id: 2);

        var recent = await service.GetRecentAsync(5, UserA);

        Assert.That(recent.Select(s => s.Id), Is.EqualTo(new[] { 2, 1 }));
    }

    [Test]
    public async Task GetRecentAsync_WhenThereAreNoSessions_ReturnsEmptyList()
    {
        var recent = await service.GetRecentAsync(5, UserA);

        Assert.That(recent, Is.Empty);
    }

    [Test]
    public async Task GetAsync_ForExistingSession_ReturnsItsFields()
    {
        var place = database.AddPlace("Atrium");
        var stored = database.AddSession(place.Id, Tuesday, 75, "Chapter 4");

        var session = await service.GetAsync(stored.Id, UserA);

        Assert.That(session, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(session.Id, Is.EqualTo(stored.Id));
            Assert.That(session.StudyPlaceId, Is.EqualTo(place.Id));
            Assert.That(session.PlaceName, Is.EqualTo("Atrium"));
            Assert.That(session.Date, Is.EqualTo(Tuesday));
            Assert.That(session.DurationMinutes, Is.EqualTo(75));
            Assert.That(session.Notes, Is.EqualTo("Chapter 4"));
        }
    }

    [Test]
    public async Task GetAsync_ForMissingSession_ReturnsNull()
    {
        var session = await service.GetAsync(999, UserA);

        Assert.That(session, Is.Null);
    }

    [Test]
    public async Task DeleteAsync_ForExistingSession_RemovesOnlyThatSession()
    {
        var place = database.AddPlace("Atrium");
        var session = database.AddSession(place.Id, Monday);
        var otherSession = database.AddSession(place.Id, Tuesday);

        var deleted = await service.DeleteAsync(session.Id, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted, Is.True);
            Assert.That(await verification.StudySessions.Select(s => s.Id).ToListAsync(), Is.EqualTo(new[] { otherSession.Id }));
            Assert.That(await verification.StudyPlaces.CountAsync(), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task DeleteAsync_ForMissingSession_ReturnsFalseAndKeepsTheData()
    {
        var place = database.AddPlace("Atrium");
        database.AddSession(place.Id, Monday);

        var deleted = await service.DeleteAsync(999, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted, Is.False);
            Assert.That(await verification.StudySessions.CountAsync(), Is.EqualTo(1));
        }
    }
}
