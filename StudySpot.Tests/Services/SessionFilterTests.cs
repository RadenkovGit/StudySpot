using StudySpot.Data;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class SessionFilterTests
{
    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudySessionService sessions = null!;

    private int atrium;
    private int cellar;
    private int hideout;

    // The ids of the sessions of user A, in the order they are added below.
    private int march1;
    private int march5Short;
    private int march5Long;
    private int march10;
    private int march31;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        sessions = new StudySessionService(context);

        atrium = database.AddPlace("Atrium").Id;
        cellar = database.AddPlace("Cellar").Id;
        hideout = database.AddPlace("Hideout", ownerId: UserB).Id;

        march1 = Add(atrium, 3, 1, 60);
        march5Short = Add(atrium, 3, 5, 30);
        march5Long = Add(cellar, 3, 5, 90);
        march10 = Add(cellar, 3, 10, 30);
        march31 = Add(atrium, 3, 31, 120);

        // These must never be counted for user A.
        database.AddSession(hideout, new DateOnly(2026, 3, 5), 500, ownerId: UserB);
        database.AddSession(atrium, new DateOnly(2026, 3, 5), 400, ownerId: null);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task WithoutFilters_ListsEverySessionOfTheUserNewestFirst()
    {
        var history = await sessions.GetHistoryAsync(new StudySessionFilter(), UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            // The two sessions of 5 March are told apart by the id.
            Assert.That(Ids(history), Is.EqualTo(new[] { march31, march10, march5Long, march5Short, march1 }));
            Assert.That(history.TotalSessions, Is.EqualTo(5));
            Assert.That(history.TotalMinutes, Is.EqualTo(330));
            Assert.That(history.HasSessions, Is.True);
        }
    }

    [Test]
    public async Task PlaceFilter_ListsOnlyThatPlace()
    {
        var history = await sessions.GetHistoryAsync(new StudySessionFilter { PlaceId = cellar }, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(history), Is.EqualTo(new[] { march10, march5Long }));
            Assert.That(history.TotalMinutes, Is.EqualTo(120));
        }
    }

    [Test]
    public async Task FromDate_IsInclusiveAndCanBeUsedAlone()
    {
        var history = await sessions.GetHistoryAsync(new StudySessionFilter { From = new DateOnly(2026, 3, 5) }, UserA, 1);

        Assert.That(Ids(history), Is.EqualTo(new[] { march31, march10, march5Long, march5Short }));
    }

    [Test]
    public async Task ToDate_IsInclusiveAndCanBeUsedAlone()
    {
        var history = await sessions.GetHistoryAsync(new StudySessionFilter { To = new DateOnly(2026, 3, 5) }, UserA, 1);

        Assert.That(Ids(history), Is.EqualTo(new[] { march5Long, march5Short, march1 }));
    }

    [Test]
    public async Task SingleDayRange_ListsThatDayOnly()
    {
        var day = new DateOnly(2026, 3, 5);
        var history = await sessions.GetHistoryAsync(new StudySessionFilter { From = day, To = day }, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(history), Is.EqualTo(new[] { march5Long, march5Short }));
            Assert.That(history.TotalMinutes, Is.EqualTo(120));
        }
    }

    [Test]
    public async Task BothBoundaries_AreInclusive()
    {
        var filter = new StudySessionFilter { From = new DateOnly(2026, 3, 1), To = new DateOnly(2026, 3, 10) };
        var history = await sessions.GetHistoryAsync(filter, UserA, 1);

        Assert.That(Ids(history), Is.EqualTo(new[] { march10, march5Long, march5Short, march1 }));
    }

    [Test]
    public async Task PlaceAndDates_AreCombined()
    {
        var filter = new StudySessionFilter { PlaceId = atrium, From = new DateOnly(2026, 3, 2), To = new DateOnly(2026, 3, 31) };
        var history = await sessions.GetHistoryAsync(filter, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(history), Is.EqualTo(new[] { march31, march5Short }));
            Assert.That(history.TotalSessions, Is.EqualTo(2));
            Assert.That(history.TotalMinutes, Is.EqualTo(150));
        }
    }

    // Equal durations and dates are ordered by id (the newest first), whatever the insertion order was.
    [TestCase(SessionSort.NewestFirst, new[] { 5, 4, 3, 2, 1 })]
    [TestCase(SessionSort.OldestFirst, new[] { 1, 2, 3, 4, 5 })]
    [TestCase(SessionSort.LongestDuration, new[] { 5, 3, 1, 4, 2 })]
    [TestCase(SessionSort.ShortestDuration, new[] { 4, 2, 1, 3, 5 })]
    public async Task EverySort_HasAFixedOrder(SessionSort sort, int[] positions)
    {
        // 1 = 1 March, 2 = short 5 March, 3 = long 5 March, 4 = 10 March, 5 = 31 March.
        var byPosition = new[] { march1, march5Short, march5Long, march10, march31 };

        var history = await sessions.GetHistoryAsync(new StudySessionFilter { Sort = sort }, UserA, 1);

        Assert.That(Ids(history), Is.EqualTo(positions.Select(p => byPosition[p - 1])));
    }

    [Test]
    public async Task EqualDurationsAndDates_FollowTheNewestIdFirst()
    {
        var first = Add(atrium, 4, 1, 45);
        var second = Add(atrium, 4, 1, 45);

        var longest = await sessions.GetHistoryAsync(new StudySessionFilter { Sort = SessionSort.LongestDuration, From = new DateOnly(2026, 4, 1) }, UserA, 1);
        var shortest = await sessions.GetHistoryAsync(new StudySessionFilter { Sort = SessionSort.ShortestDuration, From = new DateOnly(2026, 4, 1) }, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(longest), Is.EqualTo(new[] { second, first }));
            Assert.That(Ids(shortest), Is.EqualTo(new[] { second, first }));
        }
    }

    [Test]
    public async Task Totals_CoverEveryPageNotOnlyTheCurrentOne()
    {
        for (var day = 1; day <= 25; day++)
        {
            Add(atrium, 5, day, 40);
        }

        var filter = new StudySessionFilter { From = new DateOnly(2026, 5, 1), To = new DateOnly(2026, 5, 31) };
        var first = await sessions.GetHistoryAsync(filter, UserA, 1);
        var last = await sessions.GetHistoryAsync(filter, UserA, 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Sessions, Has.Count.EqualTo(10));
            Assert.That(last.Sessions, Has.Count.EqualTo(5));
            Assert.That(last.Pagination.TotalItems, Is.EqualTo(25));
            Assert.That((first.TotalSessions, first.TotalMinutes), Is.EqualTo((25, 1000L)));
            Assert.That((last.TotalSessions, last.TotalMinutes), Is.EqualTo((25, 1000L)));
        }
    }

    [Test]
    public async Task Pages_NeverRepeatOrSkipASessionWithEqualValues()
    {
        for (var number = 0; number < 23; number++)
        {
            Add(atrium, 6, 1, 45);
        }

        var filter = new StudySessionFilter { From = new DateOnly(2026, 6, 1), Sort = SessionSort.LongestDuration };
        var ids = new List<int>();

        for (var page = 1; page <= 3; page++)
        {
            ids.AddRange(Ids(await sessions.GetHistoryAsync(filter, UserA, page)));
        }

        Assert.That(ids, Has.Count.EqualTo(23).And.Unique);
    }

    [Test]
    public async Task SessionsOfOthersAndOwnerlessSessions_AreNeverCountedOrListed()
    {
        var other = await sessions.GetHistoryAsync(new StudySessionFilter(), UserB, 1);
        var hidden = await sessions.GetHistoryAsync(new StudySessionFilter { PlaceId = hideout }, UserA, 1);
        var everyDay = await sessions.GetHistoryAsync(new StudySessionFilter { From = new DateOnly(2026, 3, 5), To = new DateOnly(2026, 3, 5) }, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((other.TotalSessions, other.TotalMinutes), Is.EqualTo((1, 500L)));
            Assert.That(other.Sessions.Single().PlaceName, Is.EqualTo("Hideout"));
            Assert.That(hidden.Sessions, Is.Empty);
            Assert.That(hidden.TotalMinutes, Is.Zero);
            Assert.That(everyDay.TotalMinutes, Is.EqualTo(120));
        }
    }

    [Test]
    public async Task FiltersWithoutMatches_HaveEmptyTotalsButKnowThatSessionsExist()
    {
        var filter = new StudySessionFilter { From = new DateOnly(2027, 1, 1) };
        var history = await sessions.GetHistoryAsync(filter, UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history.Sessions, Is.Empty);
            Assert.That((history.TotalSessions, history.TotalMinutes), Is.EqualTo((0, 0L)));
            Assert.That(history.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(history.HasSessions, Is.True);
        }
    }

    [Test]
    public async Task UserWithoutSessions_HasNoHistory()
    {
        database.AddPlace("Library", ownerId: UserB, isPublic: true);

        var plain = await sessions.GetHistoryAsync(new StudySessionFilter(), "nobody", 1);
        var filtered = await sessions.GetHistoryAsync(new StudySessionFilter { From = new DateOnly(2026, 1, 1) }, "nobody", 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plain.HasSessions, Is.False);
            Assert.That(filtered.HasSessions, Is.False);
            Assert.That(filtered.TotalSessions, Is.Zero);
        }
    }

    [Test]
    public async Task RequestedPageOutsideTheRange_ShowsTheClosestPage()
    {
        var history = await sessions.GetHistoryAsync(new StudySessionFilter { PlaceId = cellar }, UserA, 50);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history.Pagination.CurrentPage, Is.EqualTo(1));
            Assert.That(history.Sessions, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task PlaceOptions_ContainOnlyThePlacesTheUserCanSee()
    {
        database.AddPlace("Commons", ownerId: UserB, isPublic: true);

        var options = await sessions.GetPlaceOptionsAsync(UserA);

        Assert.That(options.Select(o => o.Name), Is.EqualTo(new[] { "Atrium", "Cellar", "Commons" }));
    }

    private int Add(int placeId, int month, int day, int minutes)
        => database.AddSession(placeId, new DateOnly(2026, month, day), minutes).Id;

    private static List<int> Ids(StudySessionHistoryViewModel history) => history.Sessions.Select(s => s.Id).ToList();
}
