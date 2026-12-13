using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Common.ValidationConstants;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class StudyPlaceServiceTests
{
    private static readonly DateOnly SessionDate = new(2026, 3, 10);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudyPlaceService service = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudyPlaceService(context);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task GetAllAsync_WithoutFilters_ReturnsPlacesOrderedByNameThenId()
    {
        database.AddPlace("Zebra Lounge", id: 10);
        database.AddPlace("Atrium", id: 30);
        database.AddPlace("Atrium", id: 20);

        var places = await service.GetAllAsync(null, null, UserA);

        Assert.That(places.Select(p => p.Id), Is.EqualTo(new[] { 20, 30, 10 }));
    }

    [Test]
    public async Task GetAllAsync_ReturnsTheListFieldsOfAPlace()
    {
        database.AddPlace("Bean Bar", "Park Lane 3", CafeTypeId, hasWifi: true);

        var place = (await service.GetAllAsync(null, null, UserA)).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(place.Name, Is.EqualTo("Bean Bar"));
            Assert.That(place.Location, Is.EqualTo("Park Lane 3"));
            Assert.That(place.PlaceTypeName, Is.EqualTo("Cafe"));
            Assert.That(place.HasWifi, Is.True);
            Assert.That(place.HasPowerOutlets, Is.False);
        }
    }

    [Test]
    public async Task GetAllAsync_WhenThereAreNoPlaces_ReturnsEmptyList()
    {
        var places = await service.GetAllAsync(null, null, UserA);

        Assert.That(places, Is.Empty);
    }

    [TestCase("Reading")]
    [TestCase("  Reading  ")]
    public async Task GetAllAsync_WithSearch_MatchesPartOfTheName(string search)
    {
        database.AddPlace("City Reading Room");
        database.AddPlace("Corner Cafe");

        var places = await service.GetAllAsync(search, null, UserA);

        Assert.That(places.Select(p => p.Name), Is.EqualTo(new[] { "City Reading Room" }));
    }

    [Test]
    public async Task GetAllAsync_WithSearch_MatchesPartOfTheLocation()
    {
        database.AddPlace("Study Hall", "North Campus, floor 2");
        database.AddPlace("Corner Cafe", "Park Lane 3");

        var places = await service.GetAllAsync("Campus", null, UserA);

        Assert.That(places.Select(p => p.Name), Is.EqualTo(new[] { "Study Hall" }));
    }

    [Test]
    public async Task GetAllAsync_WithSearchThatMatchesNothing_ReturnsEmptyList()
    {
        database.AddPlace("Corner Cafe");

        var places = await service.GetAllAsync("Museum", null, UserA);

        Assert.That(places, Is.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task GetAllAsync_WithEmptySearch_ReturnsAllPlaces(string? search)
    {
        database.AddPlace("Atrium");
        database.AddPlace("Corner Cafe");

        var places = await service.GetAllAsync(search, null, UserA);

        Assert.That(places, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task GetAllAsync_WithSearchOfTheLongestAllowedLocation_StillSearches()
    {
        var location = new string('a', PlaceLocationMaxLength);
        database.AddPlace("Long Address", location);

        var places = await service.GetAllAsync(location, null, UserA);

        Assert.That(places, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task GetAllAsync_WithSearchLongerThanAnyStoredText_ReturnsEmptyList()
    {
        var tooLong = new string('a', PlaceLocationMaxLength + 1);
        // SQLite does not enforce column lengths, so the guard is the only reason nothing is found.
        database.AddPlace("Long Address", tooLong);

        var places = await service.GetAllAsync(tooLong, null, UserA);

        Assert.That(places, Is.Empty);
    }

    [Test]
    public async Task GetAllAsync_WithPlaceType_ReturnsOnlyThatType()
    {
        database.AddPlace("Atrium", placeTypeId: LibraryTypeId);
        database.AddPlace("Bean Bar", placeTypeId: CafeTypeId);

        var places = await service.GetAllAsync(null, CafeTypeId, UserA);

        Assert.That(places.Select(p => p.Name), Is.EqualTo(new[] { "Bean Bar" }));
    }

    [Test]
    public async Task GetAllAsync_WithSearchAndPlaceType_AppliesBoth()
    {
        database.AddPlace("Central Library", placeTypeId: LibraryTypeId);
        database.AddPlace("Central Cafe", placeTypeId: CafeTypeId);
        database.AddPlace("Harbour Cafe", placeTypeId: CafeTypeId);

        var places = await service.GetAllAsync("Central", CafeTypeId, UserA);

        Assert.That(places.Select(p => p.Name), Is.EqualTo(new[] { "Central Cafe" }));
    }

    [Test]
    public async Task GetDetailsAsync_ForExistingPlace_ReturnsItsFields()
    {
        var stored = database.AddPlace("Bean Bar", "Park Lane 3", CafeTypeId, "Quiet corner", hasPowerOutlets: true);

        var place = await service.GetDetailsAsync(stored.Id, UserA);

        Assert.That(place, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(place.Id, Is.EqualTo(stored.Id));
            Assert.That(place.Name, Is.EqualTo("Bean Bar"));
            Assert.That(place.Location, Is.EqualTo("Park Lane 3"));
            Assert.That(place.Notes, Is.EqualTo("Quiet corner"));
            Assert.That(place.PlaceTypeName, Is.EqualTo("Cafe"));
            Assert.That(place.HasWifi, Is.False);
            Assert.That(place.HasPowerOutlets, Is.True);
        }
    }

    [Test]
    public async Task GetDetailsAsync_CountsAndSumsOnlyTheSessionsOfThePlace()
    {
        var place = database.AddPlace("Atrium");
        var otherPlace = database.AddPlace("Bean Bar");
        database.AddSession(place.Id, SessionDate, 30);
        database.AddSession(place.Id, SessionDate, 45);
        database.AddSession(otherPlace.Id, SessionDate, 600);

        var details = await service.GetDetailsAsync(place.Id, UserA);

        Assert.That(details, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(details.SessionsCount, Is.EqualTo(2));
            Assert.That(details.TotalMinutes, Is.EqualTo(75));
        }
    }

    [Test]
    public async Task GetDetailsAsync_ForPlaceWithoutSessions_ReturnsZeroTotals()
    {
        var place = database.AddPlace("Atrium");

        var details = await service.GetDetailsAsync(place.Id, UserA);

        Assert.That(details, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(details.SessionsCount, Is.Zero);
            Assert.That(details.TotalMinutes, Is.Zero);
        }
    }

    [Test]
    public async Task GetDetailsAsync_ForMissingPlace_ReturnsNull()
    {
        var details = await service.GetDetailsAsync(999, UserA);

        Assert.That(details, Is.Null);
    }

    [Test]
    public async Task GetPlaceTypesAsync_ReturnsTheSeededTypesOrderedById()
    {
        var types = await service.GetPlaceTypesAsync();

        Assert.That(types.Select(t => t.Name), Is.EqualTo(new[] { "Library", "Cafe", "University", "Home", "Other" }));
    }

    [TestCase(CafeTypeId, true)]
    [TestCase(999, false)]
    public async Task PlaceTypeExistsAsync_ReportsWhetherTheTypeExists(int placeTypeId, bool expected)
    {
        var exists = await service.PlaceTypeExistsAsync(placeTypeId);

        Assert.That(exists, Is.EqualTo(expected));
    }

    [Test]
    public async Task IsOwnerAsync_ReportsWhetherThePlaceExists()
    {
        var place = database.AddPlace("Atrium");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.IsOwnerAsync(place.Id, UserA), Is.True);
            Assert.That(await service.IsOwnerAsync(place.Id + 1, UserA), Is.False);
        }
    }

    [Test]
    public async Task CreateAsync_SavesThePlaceAndReturnsItsId()
    {
        var model = new StudyPlaceFormViewModel
        {
            Name = "Bean Bar",
            Location = "Park Lane 3",
            Notes = "Quiet corner",
            HasWifi = true,
            HasPowerOutlets = true,
            PlaceTypeId = CafeTypeId
        };

        var id = await service.CreateAsync(model, UserA);

        await using var verification = database.CreateContext();
        var saved = await verification.StudyPlaces.SingleAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved.Id, Is.EqualTo(id));
            Assert.That(saved.Name, Is.EqualTo("Bean Bar"));
            Assert.That(saved.Location, Is.EqualTo("Park Lane 3"));
            Assert.That(saved.Notes, Is.EqualTo("Quiet corner"));
            Assert.That(saved.HasWifi, Is.True);
            Assert.That(saved.HasPowerOutlets, Is.True);
            Assert.That(saved.PlaceTypeId, Is.EqualTo(CafeTypeId));
        }
    }

    [Test]
    public async Task CreateAsync_WithUnknownPlaceType_IsRejectedByTheDatabase()
    {
        var model = new StudyPlaceFormViewModel { Name = "Atrium", Location = "Main Street 1", PlaceTypeId = 999 };

        Assert.That(async () => await service.CreateAsync(model, UserA), Throws.TypeOf<DbUpdateException>());

        await using var verification = database.CreateContext();
        Assert.That(await verification.StudyPlaces.AnyAsync(), Is.False);
    }

    [Test]
    public async Task GetForEditAsync_ForExistingPlace_FillsTheForm()
    {
        var stored = database.AddPlace("Bean Bar", "Park Lane 3", CafeTypeId, "Quiet corner", hasWifi: true);

        var model = await service.GetForEditAsync(stored.Id, UserA);

        Assert.That(model, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.Id, Is.EqualTo(stored.Id));
            Assert.That(model.Name, Is.EqualTo("Bean Bar"));
            Assert.That(model.Location, Is.EqualTo("Park Lane 3"));
            Assert.That(model.Notes, Is.EqualTo("Quiet corner"));
            Assert.That(model.PlaceTypeId, Is.EqualTo(CafeTypeId));
            Assert.That(model.HasWifi, Is.True);
            Assert.That(model.HasPowerOutlets, Is.False);
        }
    }

    [Test]
    public async Task GetForEditAsync_ForMissingPlace_ReturnsNull()
    {
        var model = await service.GetForEditAsync(999, UserA);

        Assert.That(model, Is.Null);
    }

    [Test]
    public async Task UpdateAsync_ForExistingPlace_ChangesOnlyThatPlace()
    {
        var place = database.AddPlace("Atrium", "Main Street 1", LibraryTypeId, "Old notes");
        var otherPlace = database.AddPlace("Corner Cafe");
        var model = new StudyPlaceEditViewModel
        {
            Id = place.Id,
            Name = "Bean Bar",
            Location = "Park Lane 3",
            Notes = null,
            HasWifi = true,
            HasPowerOutlets = true,
            PlaceTypeId = CafeTypeId
        };

        var updated = await service.UpdateAsync(model, UserA);

        await using var verification = database.CreateContext();
        var saved = await verification.StudyPlaces.SingleAsync(p => p.Id == place.Id);
        var untouched = await verification.StudyPlaces.SingleAsync(p => p.Id == otherPlace.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated, Is.EqualTo(StudyPlaceChangeResult.Success));
            Assert.That(saved.Name, Is.EqualTo("Bean Bar"));
            Assert.That(saved.Location, Is.EqualTo("Park Lane 3"));
            Assert.That(saved.Notes, Is.Null);
            Assert.That(saved.HasWifi, Is.True);
            Assert.That(saved.HasPowerOutlets, Is.True);
            Assert.That(saved.PlaceTypeId, Is.EqualTo(CafeTypeId));
            Assert.That(untouched.Name, Is.EqualTo("Corner Cafe"));
        }
    }

    [Test]
    public async Task UpdateAsync_ForMissingPlace_ReturnsNotFoundAndAddsNothing()
    {
        var model = new StudyPlaceEditViewModel
        {
            Id = 999,
            Name = "Bean Bar",
            Location = "Park Lane 3",
            PlaceTypeId = CafeTypeId
        };

        var updated = await service.UpdateAsync(model, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated, Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That(await verification.StudyPlaces.AnyAsync(), Is.False);
        }
    }

    [Test]
    public async Task GetForDeleteAsync_ForExistingPlace_IncludesTheSessionsCount()
    {
        var place = database.AddPlace("Bean Bar", "Park Lane 3", CafeTypeId);
        database.AddSession(place.Id, SessionDate);
        database.AddSession(place.Id, SessionDate);

        var model = await service.GetForDeleteAsync(place.Id, UserA);

        Assert.That(model, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.Id, Is.EqualTo(place.Id));
            Assert.That(model.Name, Is.EqualTo("Bean Bar"));
            Assert.That(model.Location, Is.EqualTo("Park Lane 3"));
            Assert.That(model.PlaceTypeName, Is.EqualTo("Cafe"));
            Assert.That(model.SessionsCount, Is.EqualTo(2));
        }
    }

    [Test]
    public async Task GetForDeleteAsync_ForMissingPlace_ReturnsNull()
    {
        var model = await service.GetForDeleteAsync(999, UserA);

        Assert.That(model, Is.Null);
    }

    [Test]
    public async Task DeleteAsync_ForExistingPlace_RemovesOnlyThatPlaceAndItsSessions()
    {
        var place = database.AddPlace("Atrium");
        var otherPlace = database.AddPlace("Bean Bar");
        database.AddSession(place.Id, SessionDate);
        database.AddSession(place.Id, SessionDate);
        var otherSession = database.AddSession(otherPlace.Id, SessionDate);

        var deleted = await service.DeleteAsync(place.Id, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted, Is.EqualTo(StudyPlaceChangeResult.Success));
            Assert.That(await verification.StudyPlaces.Select(p => p.Id).ToListAsync(), Is.EqualTo(new[] { otherPlace.Id }));
            Assert.That(await verification.StudySessions.Select(s => s.Id).ToListAsync(), Is.EqualTo(new[] { otherSession.Id }));
        }
    }

    [Test]
    public async Task DeleteAsync_ForMissingPlace_ReturnsNotFoundAndKeepsTheData()
    {
        database.AddPlace("Atrium");

        var deleted = await service.DeleteAsync(999, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deleted, Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That(await verification.StudyPlaces.CountAsync(), Is.EqualTo(1));
        }
    }
}
