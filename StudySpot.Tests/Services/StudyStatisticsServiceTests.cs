using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StudySpot.Data;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Statistics;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class StudyStatisticsServiceTests
{
    // A Wednesday, so the current week starts on 16 March 2026.
    private static readonly DateOnly Today = new(2026, 3, 18);
    private static readonly DateOnly Monday = new(2026, 3, 16);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private FixedTimeProvider clock = null!;
    private StudyStatisticsService statistics = null!;
    private int place;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        clock = new FixedTimeProvider(Today);
        statistics = new StudyStatisticsService(context, clock);
        place = database.AddPlace("Atrium").Id;
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [TestCase(StatisticsPeriod.ThisWeek)]
    [TestCase(StatisticsPeriod.ThisMonth)]
    [TestCase(StatisticsPeriod.Last30Days)]
    [TestCase(StatisticsPeriod.AllTime)]
    public async Task WithoutAnySessions_EverythingIsZero(StatisticsPeriod period)
    {
        var result = await GetAsync(period);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasSessions, Is.False);
            Assert.That(result.SessionsCount, Is.Zero);
            Assert.That(result.TotalMinutes, Is.Zero);
            Assert.That(result.AverageMinutes, Is.Zero);
            Assert.That(result.LongestMinutes, Is.Zero);
            Assert.That(result.StudyDaysCount, Is.Zero);
            Assert.That(result.PlacesCount, Is.Zero);
            Assert.That(result.TopPlaces, Is.Empty);
            Assert.That(result.Weekdays.Select(d => d.Minutes), Is.EqualTo(new long[7]));
            Assert.That(result.Weekdays.Select(d => d.BarPercentage), Is.EqualTo(new long[7]));
        }
    }

    [Test]
    public async Task APeriodWithoutSessions_IsNotAnEmptyHistory()
    {
        database.AddSession(place, Monday.AddDays(-1), 60);

        var result = await GetAsync(StatisticsPeriod.ThisWeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasSessions, Is.True);
            Assert.That(result.SessionsCount, Is.Zero);
            Assert.That(result.TopPlaces, Is.Empty);
            Assert.That(result.Weekdays, Has.Count.EqualTo(7));
        }
    }

    [Test]
    public async Task ASingleSession_IsEveryFigure()
    {
        database.AddSession(place, Today, 75);

        var result = await GetAsync(StatisticsPeriod.ThisWeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasSessions, Is.True);
            Assert.That(result.SessionsCount, Is.EqualTo(1));
            Assert.That(result.TotalMinutes, Is.EqualTo(75));
            Assert.That(result.AverageMinutes, Is.EqualTo(75));
            Assert.That(result.LongestMinutes, Is.EqualTo(75));
            Assert.That(result.StudyDaysCount, Is.EqualTo(1));
            Assert.That(result.PlacesCount, Is.EqualTo(1));
            Assert.That(result.TopPlaces.Single().Name, Is.EqualTo("Atrium"));
            Assert.That(result.TopPlaces.Single().Share, Is.EqualTo("100%"));
        }
    }

    [Test]
    public async Task RepeatedDaysAndPlaces_AreCountedOnce()
    {
        var cafe = database.AddPlace("Cafe").Id;
        database.AddSession(place, Monday, 30);
        database.AddSession(place, Monday, 40);
        database.AddSession(place, Today, 90);
        database.AddSession(cafe, Today, 15);

        var result = await GetAsync(StatisticsPeriod.ThisWeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.SessionsCount, Is.EqualTo(4));
            Assert.That(result.TotalMinutes, Is.EqualTo(175));
            Assert.That(result.AverageMinutes, Is.EqualTo(44));
            Assert.That(result.LongestMinutes, Is.EqualTo(90));
            Assert.That(result.StudyDaysCount, Is.EqualTo(2));
            Assert.That(result.PlacesCount, Is.EqualTo(2));
            Assert.That(result.TopPlaces.Select(p => (p.Name, p.SessionsCount, p.Minutes)),
                Is.EqualTo(new[] { ("Atrium", 3, 160L), ("Cafe", 1, 15L) }));
        }
    }

    [Test]
    public async Task SessionsOfOthersAndWithoutAnOwner_AreNeverCounted()
    {
        var shared = database.AddPlace("Public", isPublic: true).Id;
        database.AddSession(shared, Today, 20);
        database.AddSession(shared, Today.AddDays(-1), 500, ownerId: UserB);
        database.AddSession(shared, Today.AddDays(-2), 400, ownerId: null);
        database.AddSession(database.AddPlace("Of B", ownerId: UserB).Id, Today, 300, ownerId: UserB);

        var mine = await GetAsync(StatisticsPeriod.AllTime);
        var theirs = await GetAsync(StatisticsPeriod.AllTime, UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mine.SessionsCount, Is.EqualTo(1));
            Assert.That(mine.TotalMinutes, Is.EqualTo(20));
            Assert.That(mine.LongestMinutes, Is.EqualTo(20));
            Assert.That(mine.StudyDaysCount, Is.EqualTo(1));
            Assert.That(mine.PlacesCount, Is.EqualTo(1));
            Assert.That(mine.TopPlaces.Select(p => p.Name), Is.EqualTo(new[] { "Public" }));
            Assert.That(mine.Weekdays.Sum(d => d.Minutes), Is.EqualTo(20));
            Assert.That(theirs.TotalMinutes, Is.EqualTo(800));
        }
    }

    // The application does not allow this: a place with sessions of others cannot become private.
    [Test]
    public async Task APlaceThatTheUserCannotSee_CountsButIsNotNamed()
    {
        var hidden = database.AddPlace("Secret attic", ownerId: UserB).Id;
        database.AddSession(hidden, Today, 90);
        database.AddSession(place, Today, 30);

        var result = await GetAsync(StatisticsPeriod.ThisWeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TotalMinutes, Is.EqualTo(120));
            Assert.That(result.PlacesCount, Is.EqualTo(2));
            Assert.That(result.TopPlaces.Select(p => p.Name), Is.EqualTo(new[] { null, "Atrium" }));
            Assert.That(result.TopPlaces[0].Minutes, Is.EqualTo(90));
        }
    }

    [TestCase(StatisticsPeriod.ThisWeek, "2026-03-18", "2026-03-16")]
    // On a Monday the week is only that day, and on a Sunday it is complete.
    [TestCase(StatisticsPeriod.ThisWeek, "2026-03-16", "2026-03-16")]
    [TestCase(StatisticsPeriod.ThisWeek, "2026-03-22", "2026-03-16")]
    // A week over two months and two years.
    [TestCase(StatisticsPeriod.ThisWeek, "2026-01-02", "2025-12-29")]
    [TestCase(StatisticsPeriod.ThisMonth, "2026-03-18", "2026-03-01")]
    [TestCase(StatisticsPeriod.ThisMonth, "2026-01-01", "2026-01-01")]
    [TestCase(StatisticsPeriod.ThisMonth, "2025-12-31", "2025-12-01")]
    [TestCase(StatisticsPeriod.ThisMonth, "2024-02-29", "2024-02-01")]
    [TestCase(StatisticsPeriod.Last30Days, "2026-03-18", "2026-02-17")]
    [TestCase(StatisticsPeriod.Last30Days, "2026-01-02", "2025-12-04")]
    [TestCase(StatisticsPeriod.Last30Days, "2024-03-01", "2024-02-01")]
    [TestCase(StatisticsPeriod.Last30Days, "2023-03-01", "2023-01-31")]
    public async Task APeriod_IncludesItsFirstDayAndToday(StatisticsPeriod period, string today, string first)
    {
        clock.Today = Date(today);
        var from = Date(first);
        database.AddSession(place, from.AddDays(-1), 600);
        database.AddSession(place, from, 10);
        database.AddSession(place, clock.Today, 20);
        database.AddSession(place, clock.Today.AddDays(1), 500);

        var result = await GetAsync(period);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.From, Is.EqualTo(from));
            Assert.That(result.To, Is.EqualTo(clock.Today));
            Assert.That(result.SessionsCount, Is.EqualTo(2));
            Assert.That(result.TotalMinutes, Is.EqualTo(30));
            Assert.That(result.LongestMinutes, Is.EqualTo(20));
        }
    }

    [Test]
    public async Task AllTime_HasNoFirstDayButStopsAtToday()
    {
        database.AddSession(place, new DateOnly(2000, 1, 1), 10);
        database.AddSession(place, Today, 20);
        database.AddSession(place, Today.AddDays(1), 500);
        database.AddSession(place, Today.AddYears(1), 500);

        var result = await GetAsync(StatisticsPeriod.AllTime);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.From, Is.Null);
            Assert.That(result.To, Is.EqualTo(Today));
            Assert.That(result.SessionsCount, Is.EqualTo(2));
            Assert.That(result.TotalMinutes, Is.EqualTo(30));
            Assert.That(result.StudyDaysCount, Is.EqualTo(2));
            Assert.That(result.Weekdays.Sum(d => d.Minutes), Is.EqualTo(30));
        }
    }

    [Test]
    public async Task StudyTime_CanBeLongerThanADay()
    {
        for (var day = 0; day < 3; day++)
        {
            database.AddSession(place, Monday.AddDays(day), 600);
            database.AddSession(place, Monday.AddDays(day), 600);
        }

        var result = await GetAsync(StatisticsPeriod.ThisWeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.TotalDuration, Is.EqualTo("60 h"));
            Assert.That(result.AverageDuration, Is.EqualTo("10 h"));
            Assert.That(result.TopPlaces.Single().Duration, Is.EqualTo("60 h"));
        }
    }

    [Test]
    public async Task Weekdays_AreAddedUpFromMondayToSunday()
    {
        // Two Mondays, the Sunday between them and a Wednesday. The other days stay empty.
        database.AddSession(place, Monday.AddDays(-7), 60);
        database.AddSession(place, Monday, 30);
        database.AddSession(place, Monday.AddDays(-1), 45);
        database.AddSession(place, Today, 20);

        var result = await GetAsync(StatisticsPeriod.AllTime);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Weekdays.Select(d => d.Day), Is.EqualTo(new[]
            {
                DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
                DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
            }));
            Assert.That(result.Weekdays.Select(d => d.Minutes), Is.EqualTo(new[] { 90L, 0, 20, 0, 0, 0, 45 }));
            Assert.That(result.Weekdays.Select(d => d.BarPercentage), Is.EqualTo(new[] { 100L, 0, 22, 0, 0, 0, 50 }));
        }
    }

    // The database finds the day of the week, so every date around a new year and a leap day is compared with .NET.
    [TestCase("2023-12-28")]
    [TestCase("2024-02-26")]
    public async Task TheWeekdayOfADate_IsTheOneOfTheCalendar(string first)
    {
        for (var day = 0; day < 7; day++)
        {
            var date = Date(first).AddDays(day);
            database.AddSession(place, date, 10 + (int)date.DayOfWeek);
        }

        var result = await GetAsync(StatisticsPeriod.AllTime);

        Assert.That(result.Weekdays.Select(d => d.Minutes), Is.EqualTo(result.Weekdays.Select(d => 10L + (int)d.Day)));
    }

    [Test]
    public async Task TopPlaces_AreTheFiveWithTheMostStudyTime()
    {
        AddToday("Small", 10);
        var higherId = database.AddPlace("Twin", id: 50).Id;
        database.AddSession(higherId, Today, 100);
        AddToday("Gamma", 200);
        database.AddSession(database.AddPlace("Twin", id: 40).Id, Today, 100);
        AddToday("Alpha", 200);
        AddToday("Beta", 120, 80);
        AddToday("Zeta", 300);
        database.AddSession(place, Today.AddDays(-30), 600);

        var result = await GetAsync(StatisticsPeriod.ThisWeek);

        using (Assert.EnterMultipleScope())
        {
            // Equal times: more sessions first, then by name and at last by id.
            Assert.That(result.TopPlaces.Select(p => p.Name), Is.EqualTo(new[] { "Zeta", "Beta", "Alpha", "Gamma", "Twin" }));
            Assert.That(result.TopPlaces[4].PlaceId, Is.EqualTo(40));
            Assert.That(result.PlacesCount, Is.EqualTo(7));
            // The share is of the time of all places, also of those that are not listed.
            Assert.That(result.TopPlaces.Select(p => p.PeriodMinutes).Distinct(), Is.EqualTo(new[] { 1110L }));
            Assert.That(result.TopPlaces[0].Share, Is.EqualTo("27%"));
        }
    }

    [Test]
    public async Task Statistics_FollowTheChangesOfSessions()
    {
        var sessions = new StudySessionService(context);
        var cafe = database.AddPlace("Cafe").Id;

        await sessions.CreateAsync(
            new StudySessionFormViewModel { StudyPlaceId = place, Date = Today, DurationMinutes = 60 }, UserA);
        var created = await GetAsync(StatisticsPeriod.ThisWeek);
        var id = context.StudySessions.Single().Id;

        await sessions.UpdateAsync(
            new StudySessionEditViewModel { Id = id, StudyPlaceId = cafe, Date = Monday, DurationMinutes = 90 }, UserA);
        var edited = await GetAsync(StatisticsPeriod.ThisWeek);

        await sessions.UpdateAsync(
            new StudySessionEditViewModel { Id = id, StudyPlaceId = cafe, Date = Monday.AddDays(-1), DurationMinutes = 90 }, UserA);
        var moved = await GetAsync(StatisticsPeriod.ThisWeek);

        await sessions.DeleteAsync(id, UserA);
        var deleted = await GetAsync(StatisticsPeriod.AllTime);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created.TotalMinutes, Is.EqualTo(60));
            Assert.That(created.TopPlaces.Single().Name, Is.EqualTo("Atrium"));
            Assert.That(edited.TotalMinutes, Is.EqualTo(90));
            Assert.That(edited.TopPlaces.Single().Name, Is.EqualTo("Cafe"));
            Assert.That(edited.Weekdays[0].Minutes, Is.EqualTo(90));
            Assert.That(moved.SessionsCount, Is.Zero);
            Assert.That(moved.HasSessions, Is.True);
            Assert.That(deleted.HasSessions, Is.False);
        }
    }

    [TestCase(1)]
    [TestCase(60)]
    public async Task TheNumberOfQueries_DoesNotGrowWithTheHistory(int sessions)
    {
        for (var index = 0; index < sessions; index++)
        {
            database.AddSession(database.AddPlace($"Place {index}").Id, Today.AddDays(-index), 30);
        }

        var counter = new QueryCounter();
        using var counted = database.CreateContext(counter);

        await new StudyStatisticsService(counted, clock).GetAsync(StatisticsPeriod.AllTime, UserA);

        // The totals, the weekdays and the places.
        Assert.That(counter.Count, Is.EqualTo(3));
    }

    [Test]
    public async Task APeriodWithoutSessions_TakesTwoQueries()
    {
        var counter = new QueryCounter();
        using var counted = database.CreateContext(counter);

        await new StudyStatisticsService(counted, clock).GetAsync(StatisticsPeriod.ThisWeek, UserA);

        Assert.That(counter.Count, Is.EqualTo(2));
    }

    private Task<StudyStatisticsViewModel> GetAsync(StatisticsPeriod period, string userId = UserA)
        => statistics.GetAsync(period, userId);

    // A new place with a session of today for each of the durations.
    private void AddToday(string name, params int[] durations)
    {
        var added = database.AddPlace(name).Id;

        foreach (var minutes in durations)
        {
            database.AddSession(added, Today, minutes);
        }
    }

    private static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed class QueryCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;

            return ValueTask.FromResult(result);
        }
    }
}
