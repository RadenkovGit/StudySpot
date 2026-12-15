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
public class PlaceFilterTests
{
    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudyPlaceService service = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudyPlaceService(context);

        for (var number = 1; number <= 20; number++)
        {
            context.Users.Add(new ApplicationUser { Id = $"reviewer-{number}", UserName = $"reviewer-{number}" });
        }

        context.SaveChanges();
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task WithoutFilters_EveryVisiblePlaceIsReturned_InTheDefaultOrder()
    {
        database.AddPlace("Zebra", id: 3, isPublic: true);
        database.AddPlace("Atrium", id: 2, isPublic: false);
        database.AddPlace("Secret of B", id: 1, ownerId: UserB, isPublic: false);

        var result = await service.GetPageAsync(new StudyPlaceFilter(), UserA, 1);

        Assert.That(result.Items.Select(p => p.Id), Is.EqualTo(new[] { 2, 3 }));
    }

    [Test]
    public async Task WifiFilter_KeepsOnlyPlacesWithWifi()
    {
        database.AddPlace("With", hasWifi: true, isPublic: true);
        database.AddPlace("Without", hasWifi: false, isPublic: true);

        var names = await NamesAsync(new StudyPlaceFilter { HasWifi = true }, UserA);

        Assert.That(names, Is.EqualTo(new[] { "With" }));
    }

    [Test]
    public async Task PowerOutletsFilter_KeepsOnlyPlacesWithOutlets()
    {
        database.AddPlace("With", hasPowerOutlets: true, isPublic: true);
        database.AddPlace("Without", hasPowerOutlets: false, isPublic: true);

        var names = await NamesAsync(new StudyPlaceFilter { HasPowerOutlets = true }, UserA);

        Assert.That(names, Is.EqualTo(new[] { "With" }));
    }

    [Test]
    public async Task MyPlacesFilter_KeepsOnlyThePlacesOfTheUser_NotOwnerlessOnes()
    {
        database.AddPlace("Mine public", ownerId: UserA, isPublic: true);
        database.AddPlace("Mine private", ownerId: UserA, isPublic: false);
        database.AddPlace("Public of B", ownerId: UserB, isPublic: true);
        database.AddPlace("Sample place", ownerId: null, isPublic: true);

        var names = await NamesAsync(new StudyPlaceFilter { MineOnly = true }, UserA);

        Assert.That(names, Is.EqualTo(new[] { "Mine private", "Mine public" }));
    }

    [Test]
    public async Task FavoritesFilter_KeepsOnlyTheFavoritesOfTheUser()
    {
        var first = database.AddPlace("First", ownerId: UserB, isPublic: true);
        var second = database.AddPlace("Second", ownerId: UserB, isPublic: true);
        database.AddPlace("Third", ownerId: UserB, isPublic: true);
        await FavoriteAsync(UserA, first.Id, second.Id);
        await FavoriteAsync(UserB, second.Id);

        var forA = await NamesAsync(new StudyPlaceFilter { FavoritesOnly = true }, UserA);
        var forB = await NamesAsync(new StudyPlaceFilter { FavoritesOnly = true }, UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forA, Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(forB, Is.EqualTo(new[] { "Second" }));
        }
    }

    [Test]
    public async Task FavoritesFilter_DoesNotReturnAFavoriteThatIsNoLongerVisible()
    {
        var hidden = database.AddPlace("Hidden now", ownerId: UserB, isPublic: false);
        await FavoriteAsync(UserA, hidden.Id);

        var names = await NamesAsync(new StudyPlaceFilter { FavoritesOnly = true }, UserA);

        Assert.That(names, Is.Empty);
    }

    [Test]
    public async Task FavoritesFilter_IncludesTheOwnPrivatePlaceThatIsAFavorite()
    {
        var own = database.AddPlace("Own private", ownerId: UserA, isPublic: false);
        await FavoriteAsync(UserA, own.Id);

        var names = await NamesAsync(new StudyPlaceFilter { FavoritesOnly = true }, UserA);

        Assert.That(names, Is.EqualTo(new[] { "Own private" }));
    }

    [Test]
    public async Task ForAnAnonymousVisitor_MyPlacesAndFavoritesAreIgnored_AndPrivatePlacesStayHidden()
    {
        var shared = database.AddPlace("Shared", ownerId: UserA, isPublic: true);
        database.AddPlace("Private of A", ownerId: UserA, isPublic: false);
        database.AddPlace("Sample place", ownerId: null, isPublic: true);
        database.AddPlace("Private sample", ownerId: null, isPublic: false);
        await FavoriteAsync(UserA, shared.Id);

        var mine = await NamesAsync(new StudyPlaceFilter { MineOnly = true }, null);
        var favorites = await NamesAsync(new StudyPlaceFilter { FavoritesOnly = true }, null);
        var both = await NamesAsync(new StudyPlaceFilter { MineOnly = true, FavoritesOnly = true, Sort = PlaceSort.MostReviewed }, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mine, Is.EqualTo(new[] { "Sample place", "Shared" }));
            Assert.That(favorites, Is.EqualTo(mine));
            Assert.That(both, Is.EqualTo(mine));
        }
    }

    [Test]
    public async Task PlaceTypeAndSearch_StillWorkTogetherWithTheNewFilters()
    {
        database.AddPlace("Quiet library", "North", LibraryTypeId, hasWifi: true, isPublic: true);
        database.AddPlace("Quiet cafe", "North", CafeTypeId, hasWifi: true, isPublic: true);
        database.AddPlace("Quiet library annex", "North", LibraryTypeId, hasWifi: false, isPublic: true);
        database.AddPlace("Busy library", "North", LibraryTypeId, hasWifi: true, isPublic: true);

        var names = await NamesAsync(
            new StudyPlaceFilter { Search = "Quiet", PlaceTypeId = LibraryTypeId, HasWifi = true }, UserA);

        Assert.That(names, Is.EqualTo(new[] { "Quiet library" }));
    }

    [Test]
    public async Task AllFilters_WorkTogether()
    {
        var match = database.AddPlace("Match", "Old town", LibraryTypeId, hasWifi: true, hasPowerOutlets: true, ownerId: UserA, isPublic: true);
        var lowRated = database.AddPlace("Match low", "Old town", LibraryTypeId, hasWifi: true, hasPowerOutlets: true, ownerId: UserA, isPublic: true);
        var notFavorite = database.AddPlace("Match not favorite", "Old town", LibraryTypeId, hasWifi: true, hasPowerOutlets: true, ownerId: UserA, isPublic: true);
        var noWifi = database.AddPlace("Match no wifi", "Old town", LibraryTypeId, hasPowerOutlets: true, ownerId: UserA, isPublic: true);
        var notMine = database.AddPlace("Match not mine", "Old town", LibraryTypeId, hasWifi: true, hasPowerOutlets: true, ownerId: UserB, isPublic: true);
        await FavoriteAsync(UserA, match.Id, lowRated.Id, noWifi.Id, notMine.Id);
        await RateAsync(match.Id, 5, 4);
        await RateAsync(lowRated.Id, 2);
        await RateAsync(notFavorite.Id, 5);
        await RateAsync(noWifi.Id, 5);
        await RateAsync(notMine.Id, 5);

        var filter = new StudyPlaceFilter
        {
            Search = "Old town",
            PlaceTypeId = LibraryTypeId,
            HasWifi = true,
            HasPowerOutlets = true,
            MinRating = 4.5,
            MineOnly = true,
            FavoritesOnly = true,
            Sort = PlaceSort.HighestRated
        };

        var result = await service.GetPageAsync(filter, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Items.Select(p => p.Name), Is.EqualTo(new[] { "Match" }));
            Assert.That(result.Pagination.TotalItems, Is.EqualTo(1));
        }
    }

    [TestCase(3.0, new[] { "Exactly 3", "Exactly 4", "Exactly 4.5", "Exactly 5", "Just below 4", "Just below 4.5" })]
    [TestCase(4.0, new[] { "Exactly 4", "Exactly 4.5", "Exactly 5", "Just below 4.5" })]
    [TestCase(4.5, new[] { "Exactly 4.5", "Exactly 5" })]
    public async Task MinRating_IncludesTheThresholdItself_AndNothingBelow(double minRating, string[] expected)
    {
        await AddRatedPlaceAsync("Below 3", 3, 3, 2);
        await AddRatedPlaceAsync("Exactly 3", 3);
        await AddRatedPlaceAsync("Exactly 4", 4);
        await AddRatedPlaceAsync("Just below 4", 4, 4, 3);
        await AddRatedPlaceAsync("Exactly 4.5", 5, 4);
        await AddRatedPlaceAsync("Just below 4.5", 5, 4, 4);
        await AddRatedPlaceAsync("Exactly 5", 5, 5);

        var names = await NamesAsync(new StudyPlaceFilter { MinRating = minRating }, UserA);

        Assert.That(names, Is.EqualTo(expected));
    }

    [Test]
    public async Task MinRating_UsesTheActualAverage_NotTheRoundedOne()
    {
        // 89 / 20 = 4.45 is shown as 4.5, but it is below the 4.5 threshold.
        var almost = database.AddPlace("Almost 4.5", isPublic: true);
        await RateAsync(almost.Id, Enumerable.Repeat(5, 9).Concat(Enumerable.Repeat(4, 11)).ToArray());
        // 59 / 20 = 2.95 is shown as 3.0, but it is below the 3 threshold.
        var nearlyThree = database.AddPlace("Nearly 3", isPublic: true);
        await RateAsync(nearlyThree.Id, Enumerable.Repeat(3, 19).Append(2).ToArray());

        var forFourAndAHalf = await service.GetPageAsync(new StudyPlaceFilter { MinRating = 4.5 }, UserA, 1);
        var forThree = await service.GetPageAsync(new StudyPlaceFilter { MinRating = 3 }, UserA, 1);
        var forFour = await service.GetPageAsync(new StudyPlaceFilter { MinRating = 4 }, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forFourAndAHalf.Items, Is.Empty);
            Assert.That(forThree.Items.Select(p => p.Name), Is.EqualTo(new[] { "Almost 4.5" }));
            Assert.That(forFour.Items.Select(p => p.Name), Is.EqualTo(new[] { "Almost 4.5" }));
            Assert.That(forThree.Items.Single().AverageRating, Is.EqualTo(4.45).Within(1e-9));
        }
    }

    [Test]
    public async Task UnratedPlaces_AreIncludedWithoutMinRating_AndExcludedWithOne()
    {
        database.AddPlace("Unrated", isPublic: true);
        await AddRatedPlaceAsync("Rated", 5);

        var any = await NamesAsync(new StudyPlaceFilter(), UserA);
        var rated = await NamesAsync(new StudyPlaceFilter { MinRating = 3 }, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(any, Is.EqualTo(new[] { "Rated", "Unrated" }));
            Assert.That(rated, Is.EqualTo(new[] { "Rated" }));
        }
    }

    [Test]
    public async Task NameDescending_OrdersByNameThenById()
    {
        database.AddPlace("Beta", id: 5, isPublic: true);
        database.AddPlace("Alpha", id: 9, isPublic: true);
        database.AddPlace("Beta", id: 2, isPublic: true);

        var result = await service.GetPageAsync(new StudyPlaceFilter { Sort = PlaceSort.NameDescending }, UserA, 1);

        Assert.That(result.Items.Select(p => p.Id), Is.EqualTo(new[] { 2, 5, 9 }));
    }

    [Test]
    public async Task HighestRated_PutsUnratedLast_AndBreaksTiesByCountThenNameThenId()
    {
        await AddRatedPlaceWithIdAsync(1, "Unrated B");
        await AddRatedPlaceWithIdAsync(2, "Unrated A");
        await AddRatedPlaceWithIdAsync(3, "Four once", 4);
        await AddRatedPlaceWithIdAsync(4, "Four twice", new[] { 4, 4 });
        await AddRatedPlaceWithIdAsync(5, "Five", 5);
        await AddRatedPlaceWithIdAsync(7, "Same A", 3);
        await AddRatedPlaceWithIdAsync(6, "Same A", 3);

        var result = await service.GetPageAsync(new StudyPlaceFilter { Sort = PlaceSort.HighestRated }, UserA, 1);

        Assert.That(
            result.Items.Select(p => p.Id),
            Is.EqualTo(new[] { 5, 4, 3, 6, 7, 2, 1 }));
    }

    [Test]
    public async Task MostReviewed_OrdersByCount_ThenNameThenId()
    {
        await AddRatedPlaceWithIdAsync(1, "Two", new[] { 1, 1 });
        await AddRatedPlaceWithIdAsync(2, "Three", new[] { 5, 5, 5 });
        await AddRatedPlaceWithIdAsync(4, "One B", 3);
        await AddRatedPlaceWithIdAsync(5, "One A", 3);
        await AddRatedPlaceWithIdAsync(3, "None");

        var result = await service.GetPageAsync(new StudyPlaceFilter { Sort = PlaceSort.MostReviewed }, UserA, 1);

        Assert.That(result.Items.Select(p => p.Id), Is.EqualTo(new[] { 2, 1, 5, 4, 3 }));
    }

    [TestCase(PlaceSort.NameAscending)]
    [TestCase(PlaceSort.NameDescending)]
    [TestCase(PlaceSort.HighestRated)]
    [TestCase(PlaceSort.MostReviewed)]
    public async Task EverySortOrder_GivesTheSamePlacesOnEveryPage_WithoutGapsOrRepeats(PlaceSort sort)
    {
        // Many places share the same name, rating and review count, so only the id tells them apart.
        for (var number = 1; number <= 25; number++)
        {
            await AddRatedPlaceWithIdAsync(number, "Same name", number % 2 == 0 ? new[] { 4 } : Array.Empty<int>());
        }

        var filter = new StudyPlaceFilter { Sort = sort };
        var all = new List<int>();

        for (var page = 1; page <= 3; page++)
        {
            all.AddRange((await service.GetPageAsync(filter, UserA, page)).Items.Select(p => p.Id));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(all, Has.Count.EqualTo(25).And.Unique);
            Assert.That(all, Is.EquivalentTo(Enumerable.Range(1, 25)));
        }
    }

    [Test]
    public async Task Pagination_CountsOnlyThePlacesThatMatchTheFilters()
    {
        for (var number = 1; number <= 23; number++)
        {
            database.AddPlace($"Wifi {number:00}", hasWifi: true, isPublic: true);
            database.AddPlace($"No wifi {number:00}", isPublic: true);
        }

        var filter = new StudyPlaceFilter { HasWifi = true };
        var second = await service.GetPageAsync(filter, UserA, 2);
        var third = await service.GetPageAsync(filter, UserA, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(third.Pagination.TotalItems, Is.EqualTo(23));
            Assert.That(third.Pagination.TotalPages, Is.EqualTo(3));
            Assert.That(second.Items.Select(p => p.Name), Is.EqualTo(Enumerable.Range(11, 10).Select(n => $"Wifi {n:00}")));
            Assert.That(third.Items.Select(p => p.Name), Is.EqualTo(new[] { "Wifi 21", "Wifi 22", "Wifi 23" }));
        }
    }

    [Test]
    public async Task WhenNothingMatches_TheResultIsAnEmptyFirstPage()
    {
        database.AddPlace("Plain", isPublic: true);

        var result = await service.GetPageAsync(new StudyPlaceFilter { HasWifi = true, MinRating = 4, Sort = PlaceSort.HighestRated }, UserA, 5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Items, Is.Empty);
            Assert.That(result.Pagination.TotalItems, Is.EqualTo(0));
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task APrivatePlaceOfAnotherUser_IsNeverReturned_WhateverTheFilterOrOrder()
    {
        var secret = database.AddPlace("Secret", hasWifi: true, hasPowerOutlets: true, ownerId: UserB, isPublic: false);
        await FavoriteAsync(UserA, secret.Id);
        context.Reviews.Add(new Review { StudyPlaceId = secret.Id, UserId = "reviewer-1", Rating = 5, Comment = "Should not exist", CreatedOnUtc = DateTime.UtcNow });
        await context.SaveChangesAsync();

        foreach (var sort in Enum.GetValues<PlaceSort>())
        {
            var filter = new StudyPlaceFilter { HasWifi = true, HasPowerOutlets = true, MinRating = 3, FavoritesOnly = true, Sort = sort };
            var withFilters = await service.GetPageAsync(filter, UserA, 1);
            var plain = await service.GetPageAsync(new StudyPlaceFilter { Sort = sort }, UserA, 1);

            Assert.That(withFilters.Items.Concat(plain.Items), Is.Empty, sort.ToString());
        }
    }

    [Test]
    public async Task TheListItems_CarryTheCountAndAverageOfTheReviews()
    {
        await AddRatedPlaceAsync("Rated", 5, 4, 4);

        var item = (await service.GetPageAsync(new StudyPlaceFilter(), UserA, 1)).Items.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.ReviewsCount, Is.EqualTo(3));
            Assert.That(item.AverageRating, Is.EqualTo(13 / 3.0).Within(1e-9));
        }
    }

    private async Task<List<string>> NamesAsync(StudyPlaceFilter filter, string? userId)
        => (await service.GetPageAsync(filter, userId, 1)).Items.Select(p => p.Name).ToList();

    private async Task AddRatedPlaceAsync(string name, params int[] ratings)
        => await AddRatedPlaceWithIdAsync(0, name, ratings);

    private async Task AddRatedPlaceWithIdAsync(int id, string name, params int[] ratings)
    {
        var place = database.AddPlace(name, id: id, isPublic: true);
        await RateAsync(place.Id, ratings);
    }

    private async Task RateAsync(int placeId, params int[] ratings)
    {
        for (var index = 0; index < ratings.Length; index++)
        {
            context.Reviews.Add(new Review
            {
                StudyPlaceId = placeId,
                UserId = $"reviewer-{index + 1}",
                Rating = ratings[index],
                Comment = "A fair opinion",
                CreatedOnUtc = DateTime.UtcNow
            });
        }

        await context.SaveChangesAsync();
    }

    private async Task FavoriteAsync(string userId, params int[] placeIds)
    {
        foreach (var placeId in placeIds)
        {
            context.Favorites.Add(new Favorite { UserId = userId, StudyPlaceId = placeId, CreatedOnUtc = DateTime.UtcNow });
        }

        await context.SaveChangesAsync();
    }
}
