using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class FavoriteServiceTests
{
    private static readonly DateTime FirstMoment = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private FavoriteService service = null!;
    private StudyPlaceService places = null!;

    private int publicOfA;
    private int privateOfA;
    private int publicOfB;
    private int privateOfB;
    private int ownerlessPublic;
    private int ownerlessPrivate;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new FavoriteService(context);
        places = new StudyPlaceService(context);

        publicOfA = database.AddPlace("Public of A", isPublic: true).Id;
        privateOfA = database.AddPlace("Private of A").Id;
        publicOfB = database.AddPlace("Public of B", ownerId: UserB, isPublic: true).Id;
        privateOfB = database.AddPlace("Private of B", ownerId: UserB).Id;
        ownerlessPublic = database.AddPlace("Sample", ownerId: null, isPublic: true).Id;
        ownerlessPrivate = database.AddPlace("Legacy", ownerId: null).Id;
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task AddAsync_ForEveryPlaceTheUserCanSee_StoresTheFavorite()
    {
        var before = DateTime.UtcNow;

        foreach (var placeId in new[] { publicOfA, privateOfA, publicOfB, ownerlessPublic })
        {
            Assert.That(await service.AddAsync(placeId, UserA), Is.True);
        }

        var stored = await StoredAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                stored.Select(f => f.StudyPlaceId),
                Is.EquivalentTo(new[] { publicOfA, privateOfA, publicOfB, ownerlessPublic }));
            Assert.That(stored.Select(f => f.UserId), Is.All.EqualTo(UserA));
            Assert.That(stored.Select(f => f.CreatedOnUtc), Is.All.InRange(before, DateTime.UtcNow));
        }
    }

    [Test]
    public async Task AddAsync_ForAHiddenOrMissingPlace_ReturnsFalse()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.AddAsync(privateOfB, UserA), Is.False);
            Assert.That(await service.AddAsync(ownerlessPrivate, UserA), Is.False);
            Assert.That(await service.AddAsync(999, UserA), Is.False);
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void AddAsync_WithoutAUser_Throws(string? userId)
    {
        Assert.That(async () => await service.AddAsync(publicOfA, userId!), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public async Task AddAsync_Twice_KeepsTheFirstFavorite()
    {
        AddFavorite(publicOfA, UserA, FirstMoment);

        var added = await service.AddAsync(publicOfA, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(added, Is.True);
            Assert.That((await StoredAsync()).Select(f => f.CreatedOnUtc), Is.EqualTo(new[] { FirstMoment }));
        }
    }

    [Test]
    public void Database_DoesNotAllowTheSameFavoriteTwice()
    {
        AddFavorite(publicOfA, UserA);

        Assert.That(() => AddFavorite(publicOfA, UserA), Throws.InstanceOf<DbUpdateException>());
    }

    [Test]
    public async Task IsFavoriteAsync_IsAnsweredForEachUserSeparately()
    {
        AddFavorite(publicOfA, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.IsFavoriteAsync(publicOfA, UserA), Is.True);
            Assert.That(await service.IsFavoriteAsync(publicOfA, UserB), Is.False);
            Assert.That(await service.IsFavoriteAsync(publicOfB, UserA), Is.False);
        }
    }

    [Test]
    public async Task RemoveAsync_RemovesOnlyTheFavoriteOfThatUser()
    {
        AddFavorite(publicOfA, UserA);
        AddFavorite(publicOfA, UserB);
        AddFavorite(publicOfB, UserA);

        await service.RemoveAsync(publicOfA, UserA);
        await service.RemoveAsync(publicOfA, UserA);
        await service.RemoveAsync(999, UserA);

        Assert.That(
            (await StoredAsync()).Select(f => (f.UserId, f.StudyPlaceId)),
            Is.EquivalentTo(new[] { (UserB, publicOfA), (UserA, publicOfB) }));
    }

    [Test]
    public async Task GetPageAsync_ReturnsTheNewestFavoritesFirst()
    {
        AddFavorite(ownerlessPublic, UserA, FirstMoment.AddDays(2));
        AddFavorite(publicOfA, UserA, FirstMoment);
        AddFavorite(publicOfB, UserA, FirstMoment.AddDays(1));
        AddFavorite(privateOfA, UserA, FirstMoment);

        var result = await service.GetPageAsync(UserA, 1);

        // Favorites of the same moment are ordered by the place, the higher id first.
        Assert.That(
            result.Items.Select(p => p.Id),
            Is.EqualTo(new[] { ownerlessPublic, publicOfB, privateOfA, publicOfA }));
    }

    [Test]
    public async Task GetPageAsync_ReturnsTheListFieldsOfThePlace()
    {
        var cafe = database.AddPlace(
            "Cafe", "Side street", CafeTypeId, hasWifi: true, hasPowerOutlets: true, isPublic: true).Id;
        AddFavorite(cafe, UserA);

        var place = (await service.GetPageAsync(UserA, 1)).Items.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((place.Id, place.Name, place.Location), Is.EqualTo((cafe, "Cafe", "Side street")));
            Assert.That(place.PlaceTypeName, Is.EqualTo("Cafe"));
            Assert.That((place.HasWifi, place.HasPowerOutlets, place.IsPublic), Is.EqualTo((true, true, true)));
        }
    }

    [Test]
    public async Task GetPageAsync_ShowsOnlyTheUsersOwnFavoritesOfPlacesStillVisible()
    {
        AddFavorite(publicOfA, UserA);
        AddFavorite(publicOfB, UserB);
        // Such rows are removed when a place is hidden. The list does not depend on that.
        AddFavorite(privateOfB, UserA);
        AddFavorite(ownerlessPrivate, UserA);

        var ofA = await service.GetPageAsync(UserA, 1);
        var ofNobody = await service.GetPageAsync(null!, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ofA.Items.Select(p => p.Id), Is.EqualTo(new[] { publicOfA }));
            Assert.That(ofA.Pagination.TotalItems, Is.EqualTo(1));
            Assert.That(ofNobody.Items, Is.Empty);
        }
    }

    [Test]
    public async Task GetPageAsync_WithoutFavorites_HasOneEmptyPage()
    {
        var result = await service.GetPageAsync(UserA, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Items, Is.Empty);
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(result.Pagination.TotalItems, Is.Zero);
        }
    }

    [TestCase(int.MinValue, 1, 0, 10)]
    [TestCase(0, 1, 0, 10)]
    [TestCase(1, 1, 0, 10)]
    [TestCase(2, 2, 10, 10)]
    [TestCase(3, 3, 20, 3)]
    [TestCase(int.MaxValue, 3, 20, 3)]
    public async Task GetPageAsync_SplitsTheFavoritesIntoPagesOfTen(int requested, int page, int first, int count)
    {
        var ids = AddFavoritePlaces(23);

        var result = await service.GetPageAsync(UserA, requested);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(page));
            Assert.That(result.Pagination.TotalPages, Is.EqualTo(3));
            Assert.That(result.Items.Select(p => p.Id), Is.EqualTo(Enumerable.Reverse(ids).Skip(first).Take(count)));
        }
    }

    [Test]
    public async Task RemovingTheOnlyFavoriteOfTheLastPage_ShowsThePageBefore()
    {
        var ids = AddFavoritePlaces(11);

        await service.RemoveAsync(ids[0], UserA);
        var result = await service.GetPageAsync(UserA, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(result.Items, Has.Count.EqualTo(10));
        }
    }

    [Test]
    public async Task HidingAPlace_RemovesItFromTheFavoritesOfOthersOnly()
    {
        AddFavorite(publicOfA, UserA);
        AddFavorite(publicOfA, UserB);
        AddFavorite(publicOfB, UserB);

        var result = await places.UpdateAsync(Changes(publicOfA, isPublic: false), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.Success));
            Assert.That(
                (await StoredAsync()).Select(f => (f.UserId, f.StudyPlaceId)),
                Is.EquivalentTo(new[] { (UserA, publicOfA), (UserB, publicOfB) }));
        }
    }

    [Test]
    public async Task ChangingAPlaceThatStaysPublic_KeepsTheFavorites()
    {
        AddFavorite(publicOfA, UserB);

        await places.UpdateAsync(Changes(publicOfA, isPublic: true), UserA);

        Assert.That(await StoredAsync(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HidingAPlaceThatOthersStudiedAt_IsRefusedAndKeepsTheFavorites()
    {
        AddFavorite(publicOfA, UserB);
        database.AddSession(publicOfA, new DateOnly(2026, 3, 1), ownerId: UserB);

        var result = await places.UpdateAsync(Changes(publicOfA, isPublic: false), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.UsedByOthers));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(1));
        }
    }

    [Test]
    public async Task DeletingAPlace_RemovesItFromEveryonesFavorites()
    {
        AddFavorite(publicOfA, UserA);
        AddFavorite(publicOfA, UserB);
        AddFavorite(publicOfB, UserA);

        var result = await places.DeleteAsync(publicOfA, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.Success));
            Assert.That((await StoredAsync()).Select(f => f.StudyPlaceId), Is.EqualTo(new[] { publicOfB }));
        }
    }

    [Test]
    public async Task DeletingAPlaceThatOthersStudiedAt_IsRefusedAndKeepsTheFavorites()
    {
        AddFavorite(publicOfA, UserA);
        AddFavorite(publicOfA, UserB);
        database.AddSession(publicOfA, new DateOnly(2026, 3, 1), ownerId: UserB);

        var result = await places.DeleteAsync(publicOfA, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.UsedByOthers));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task ChangingAPlaceOfAnotherUser_KeepsTheFavorites()
    {
        AddFavorite(publicOfA, UserA);
        AddFavorite(publicOfA, UserB);

        var updated = await places.UpdateAsync(Changes(publicOfA, isPublic: false), UserB);
        var deleted = await places.DeleteAsync(publicOfA, UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated, Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That(deleted, Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(2));
        }
    }

    private static StudyPlaceEditViewModel Changes(int id, bool isPublic) => new()
    {
        Id = id,
        Name = "Renamed",
        Location = "Main Street 1",
        PlaceTypeId = LibraryTypeId,
        IsPublic = isPublic
    };

    private void AddFavorite(int placeId, string userId, DateTime? createdOnUtc = null)
    {
        using var setup = database.CreateContext();
        setup.Favorites.Add(new Favorite
        {
            UserId = userId,
            StudyPlaceId = placeId,
            CreatedOnUtc = createdOnUtc ?? FirstMoment
        });
        setup.SaveChanges();
    }

    // Favorites of user A, returned from the oldest to the newest.
    private List<int> AddFavoritePlaces(int count)
    {
        var ids = new List<int>();

        for (var number = 0; number < count; number++)
        {
            ids.Add(database.AddPlace($"Place {number}").Id);
            AddFavorite(ids[number], UserA, FirstMoment.AddMinutes(number));
        }

        return ids;
    }

    private async Task<List<Favorite>> StoredAsync()
    {
        using var verification = database.CreateContext();

        return await verification.Favorites.ToListAsync();
    }
}
