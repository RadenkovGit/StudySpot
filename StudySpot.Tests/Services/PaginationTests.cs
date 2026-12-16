using StudySpot.Data;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyPlaces;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class PaginationTests
{
    private static readonly DateOnly FirstDay = new(2026, 3, 1);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudyPlaceService places = null!;
    private StudySessionService sessions = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        places = new StudyPlaceService(context);
        sessions = new StudySessionService(context);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [TestCase(1, 1, 10)]
    [TestCase(2, 11, 10)]
    [TestCase(3, 21, 5)]
    public async Task Places_AreSplitIntoPagesInNameOrder(int page, int first, int count)
    {
        // Added backwards, so that the order cannot come from the insertion order.
        for (var number = 25; number >= 1; number--)
        {
            database.AddPlace($"Place {number:00}");
        }

        var result = await places.GetPageAsync(new StudyPlaceFilter(), UserA, page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                result.Items.Select(p => p.Name),
                Is.EqualTo(Enumerable.Range(first, count).Select(number => $"Place {number:00}")));
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(page));
            Assert.That(result.Pagination.PageSize, Is.EqualTo(10));
            Assert.That(result.Pagination.TotalItems, Is.EqualTo(25));
            Assert.That(result.Pagination.TotalPages, Is.EqualTo(3));
        }
    }

    [Test]
    public async Task EmptyLists_HaveNoItemsOnTheirOnlyPage()
    {
        var placePage = await places.GetPageAsync(new StudyPlaceFilter(), UserA, 3);
        var sessionPage = await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(placePage.Items, Is.Empty);
            Assert.That(placePage.Pagination.TotalItems, Is.Zero);
            Assert.That(placePage.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(sessionPage.Sessions, Is.Empty);
            Assert.That(sessionPage.Pagination.TotalItems, Is.Zero);
            Assert.That(sessionPage.Pagination.CurrentPage, Is.EqualTo(1));
        }
    }

    [TestCase(10, 1, 10)]
    [TestCase(11, 2, 1)]
    [TestCase(20, 2, 10)]
    public async Task Places_AtThePageBoundary_HaveTheExpectedLastPage(int total, int lastPage, int onLastPage)
    {
        for (var number = 0; number < total; number++)
        {
            database.AddPlace($"Place {number:00}");
        }

        var result = await places.GetPageAsync(new StudyPlaceFilter(), UserA, lastPage);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.TotalPages, Is.EqualTo(lastPage));
            Assert.That(result.Items, Has.Count.EqualTo(onLastPage));
        }
    }

    [Test]
    public async Task Places_WithTheSameName_AreOrderedByIdAcrossPages()
    {
        for (var id = 115; id >= 101; id--)
        {
            database.AddPlace("Reading room", id: id);
        }

        var first = await places.GetPageAsync(new StudyPlaceFilter(), UserA, 1);
        var second = await places.GetPageAsync(new StudyPlaceFilter(), UserA, 2);

        Assert.That(first.Items.Concat(second.Items).Select(p => p.Id), Is.EqualTo(Enumerable.Range(101, 15)));
    }

    [TestCase(UserA, 23)]
    [TestCase(null, 11)]
    public async Task Places_SearchAndTypeAreAppliedToAccessiblePlacesBeforeCounting(string? userId, int expected)
    {
        for (var number = 0; number < 12; number++)
        {
            database.AddPlace($"Quiet own {number:00}", ownerId: UserA);
        }

        for (var number = 0; number < 11; number++)
        {
            database.AddPlace($"Shared {number:00}", location: "Quiet street", ownerId: UserB, isPublic: true);
        }

        database.AddPlace("Quiet private of B", ownerId: UserB);
        database.AddPlace("Quiet legacy", ownerId: null);
        database.AddPlace("Quiet cafe", placeTypeId: CafeTypeId, isPublic: true, ownerId: UserB);
        database.AddPlace("Loud library", isPublic: true);

        // The library of user A is public as well, so anonymous visitors find it only without the search.
        var result = await places.GetPageAsync(new StudyPlaceFilter { Search = "Quiet", PlaceTypeId = LibraryTypeId }, userId, 2);
        var everyMatch = (await places.GetPageAsync(new StudyPlaceFilter { Search = "Quiet", PlaceTypeId = LibraryTypeId }, userId, 1)).Items.Concat(result.Items);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.TotalItems, Is.EqualTo(expected));
            Assert.That(everyMatch.Select(p => p.Name), Has.None.EqualTo("Quiet private of B")
                .And.None.EqualTo("Quiet legacy")
                .And.None.EqualTo("Quiet cafe")
                .And.None.EqualTo("Loud library"));
        }
    }

    [Test]
    public async Task Places_WithASearchLongerThanAnyStoredText_CountNothing()
    {
        database.AddPlace("Atrium");

        var result = await places.GetPageAsync(new StudyPlaceFilter { Search = new string('a', 500) }, UserA, 4);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Items, Is.Empty);
            Assert.That(result.Pagination.TotalItems, Is.Zero);
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(1));
        }
    }

    [TestCase(int.MinValue, 1, 10)]
    [TestCase(0, 1, 10)]
    [TestCase(-3, 1, 10)]
    [TestCase(3, 2, 2)]
    [TestCase(int.MaxValue, 2, 2)]
    public async Task InvalidPageNumbers_ShowTheClosestPage(int requested, int page, int count)
    {
        var place = database.AddPlace("Place 00");

        for (var number = 1; number < 12; number++)
        {
            database.AddPlace($"Place {number:00}");
        }

        for (var day = 0; day < 12; day++)
        {
            database.AddSession(place.Id, FirstDay.AddDays(day));
        }

        var placePage = await places.GetPageAsync(new StudyPlaceFilter(), UserA, requested);
        var sessionPage = await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, requested);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(placePage.Pagination.CurrentPage, Is.EqualTo(page));
            Assert.That(placePage.Items, Has.Count.EqualTo(count));
            Assert.That(sessionPage.Pagination.CurrentPage, Is.EqualTo(page));
            Assert.That(sessionPage.Sessions, Has.Count.EqualTo(count));
        }
    }

    [Test]
    public async Task Sessions_AreOrderedByDateThenIdAcrossPages()
    {
        var place = database.AddPlace("Atrium");

        // Ids 201-212 share the newer date and 101-112 the older one, added in mixed order.
        for (var number = 1; number <= 12; number++)
        {
            database.AddSession(place.Id, FirstDay, id: 100 + number);
            database.AddSession(place.Id, FirstDay.AddDays(1), id: 200 + number);
        }

        var all = new List<int>();

        for (var page = 1; page <= 3; page++)
        {
            all.AddRange((await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, page)).Sessions.Select(s => s.Id));
        }

        var expected = Enumerable.Range(201, 12).Reverse().Concat(Enumerable.Range(101, 12).Reverse());
        Assert.That(all, Is.EqualTo(expected));
    }

    [Test]
    public async Task Sessions_CountOnlyTheUsersOwn()
    {
        var shared = database.AddPlace("Shared", isPublic: true);

        for (var day = 0; day < 12; day++)
        {
            database.AddSession(shared.Id, FirstDay.AddDays(day), ownerId: UserA);
            database.AddSession(shared.Id, FirstDay.AddDays(day), ownerId: UserB, notes: "of B");
        }

        database.AddSession(shared.Id, FirstDay, ownerId: null, notes: "without owner");

        var first = await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, 1);
        var last = await sessions.GetHistoryAsync(new StudySessionFilter { PlaceId = shared.Id }, UserA, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Pagination.TotalItems, Is.EqualTo(12));
            Assert.That(last.Pagination.TotalItems, Is.EqualTo(12));
            Assert.That(last.Sessions, Has.Count.EqualTo(2));
            Assert.That(first.Sessions.Concat(last.Sessions).Select(s => s.Notes), Is.All.Null);
        }
    }

    [Test]
    public async Task Sessions_OfOnePlace_ArePagedSeparately()
    {
        var atrium = database.AddPlace("Atrium");
        var cellar = database.AddPlace("Cellar");

        for (var day = 0; day < 13; day++)
        {
            database.AddSession(atrium.Id, FirstDay.AddDays(day));
            database.AddSession(cellar.Id, FirstDay.AddDays(day));
        }

        var result = await sessions.GetHistoryAsync(new StudySessionFilter { PlaceId = atrium.Id }, UserA, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.TotalItems, Is.EqualTo(13));
            Assert.That(result.Sessions, Has.Count.EqualTo(3));
            Assert.That(result.Sessions.Select(s => s.StudyPlaceId), Is.All.EqualTo(atrium.Id));
        }
    }

    [Test]
    public async Task DeletingTheOnlySessionOfTheLastPage_ShowsThePageBefore()
    {
        var place = database.AddPlace("Atrium");

        for (var day = 0; day < 11; day++)
        {
            database.AddSession(place.Id, FirstDay.AddDays(day));
        }

        var oldest = (await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, 2)).Sessions.Single();
        await sessions.DeleteAsync(oldest.Id, UserA);
        var result = await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(result.Pagination.TotalPages, Is.EqualTo(1));
            Assert.That(result.Sessions, Has.Count.EqualTo(10));
        }
    }

    [Test]
    public async Task DeletingTheOnlyPlaceOfTheLastPage_ShowsThePageBefore()
    {
        for (var number = 0; number < 11; number++)
        {
            database.AddPlace($"Place {number:00}");
        }

        var last = (await places.GetPageAsync(new StudyPlaceFilter(), UserA, 2)).Items.Single();
        await places.DeleteAsync(last.Id, UserA);
        var result = await places.GetPageAsync(new StudyPlaceFilter(), UserA, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(result.Items, Has.Count.EqualTo(10));
        }
    }
}
