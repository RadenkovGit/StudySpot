using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyGoals;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class StudyGoalProgressTests
{
    // A Wednesday, so the current week is 14-20 December 2026.
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static readonly DateOnly ThisWeek = new(2026, 12, 14);
    private static readonly DateOnly NextWeek = new(2026, 12, 21);
    private static readonly DateOnly LastWeek = new(2026, 12, 7);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private FixedTimeProvider clock = null!;
    private StudyGoalService goals = null!;
    private int place;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        clock = new FixedTimeProvider(Today);
        goals = new StudyGoalService(context, clock);
        place = database.AddPlace("Atrium").Id;
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task WithoutSessions_NothingIsStudied()
    {
        AddGoal(ThisWeek, 120);

        var goal = await CurrentAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.StudiedMinutes, Is.Zero);
            Assert.That(goal.Percentage, Is.Zero);
            Assert.That(goal.IsAchieved, Is.False);
        }
    }

    [TestCase(new[] { 30 }, 30, 25, false)]
    [TestCase(new[] { 60, 59 }, 119, 99, false)]
    [TestCase(new[] { 60, 60 }, 120, 100, true)]
    [TestCase(new[] { 60, 90 }, 150, 125, true)]
    public async Task Sessions_AreAddedUpAgainstTheTarget(int[] durations, int studied, int percentage, bool achieved)
    {
        AddGoal(ThisWeek, 120);

        foreach (var duration in durations)
        {
            database.AddSession(place, Today, duration);
        }

        var goal = await CurrentAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.StudiedMinutes, Is.EqualTo(studied));
            Assert.That(goal.Percentage, Is.EqualTo(percentage));
            Assert.That(goal.IsAchieved, Is.EqualTo(achieved));
        }
    }

    [Test]
    public async Task MoreThanADay_IsNotCutOff()
    {
        AddGoal(ThisWeek, 30 * 60);

        for (var i = 0; i < 4; i++)
        {
            database.AddSession(place, Today, 600);
        }

        var goal = await CurrentAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.StudiedMinutes, Is.EqualTo(2400));
            Assert.That(goal.Studied, Is.EqualTo("40 h"));
            Assert.That(goal.Extra, Is.EqualTo("10 h"));
            Assert.That(goal.Percentage, Is.EqualTo(133));
        }
    }

    [Test]
    public async Task Sessions_AreCountedFromMondayToSundayOfTheirWeek()
    {
        AddGoal(LastWeek, 120);
        database.AddSession(place, LastWeek.AddDays(-1), 5);
        database.AddSession(place, LastWeek, 10);
        database.AddSession(place, LastWeek.AddDays(6), 20);
        database.AddSession(place, LastWeek.AddDays(7), 40);

        Assert.That((await OthersAsync()).Single().StudiedMinutes, Is.EqualTo(30));
    }

    [Test]
    public async Task TheCurrentWeek_IsCountedThroughToday()
    {
        AddGoal(ThisWeek, 120);
        database.AddSession(place, ThisWeek.AddDays(-1), 5);
        database.AddSession(place, ThisWeek, 10);
        database.AddSession(place, Today, 20);
        // The form refuses future dates, but such a record must not count if it exists.
        database.AddSession(place, Today.AddDays(1), 40);

        Assert.That((await CurrentAsync()).StudiedMinutes, Is.EqualTo(30));
    }

    [Test]
    public async Task UpcomingGoals_HaveNoStudyTime()
    {
        AddGoal(NextWeek, 120);
        database.AddSession(place, Today, 60);
        database.AddSession(place, NextWeek, 90);

        var goal = (await OthersAsync()).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.Status, Is.EqualTo(StudyGoalStatus.Upcoming));
            Assert.That(goal.StudiedMinutes, Is.Zero);
        }
    }

    // Weeks that cross a month, a year and 29 February.
    [TestCase("2027-01-06", "2026-11-30", "2026-11-30", "2026-12-06")]
    [TestCase("2027-01-06", "2026-12-28", "2026-12-31", "2027-01-01")]
    [TestCase("2028-03-08", "2028-02-28", "2028-02-29", "2028-03-05")]
    public async Task Weeks_CanCrossMonthsYearsAndLeapDays(string today, string week, string first, string second)
    {
        clock.Today = DateOnly.Parse(today);
        var monday = DateOnly.Parse(week);
        AddGoal(monday, 60);
        database.AddSession(place, DateOnly.Parse(first), 25);
        database.AddSession(place, DateOnly.Parse(second), 35);
        database.AddSession(place, monday.AddDays(-1), 500);
        database.AddSession(place, monday.AddDays(7), 500);

        var goal = (await OthersAsync()).Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.StudiedMinutes, Is.EqualTo(60));
            Assert.That(goal.IsAchieved, Is.True);
        }
    }

    [Test]
    public async Task SessionsRecordedBeforeTheGoal_Count()
    {
        database.AddSession(place, ThisWeek, 45);

        await goals.CreateAsync(new StudyGoalFormViewModel { Date = Today, Hours = 1, Minutes = 0 }, UserA);

        Assert.That((await CurrentAsync()).StudiedMinutes, Is.EqualTo(45));
    }

    [Test]
    public async Task OnlyTheUsersOwnSessions_Count()
    {
        AddGoal(ThisWeek, 600);
        AddGoal(ThisWeek, 600, UserB);
        var publicPlace = database.AddPlace("Hall", ownerId: null, isPublic: true).Id;
        var hiddenPlaceOfB = database.AddPlace("Den", ownerId: UserB).Id;

        // Every place of the user's history counts, also one that is no longer visible to them.
        database.AddSession(place, Today, 10);
        database.AddSession(publicPlace, Today, 20);
        database.AddSession(hiddenPlaceOfB, Today, 30);
        database.AddSession(publicPlace, Today, 100, ownerId: UserB);
        database.AddSession(publicPlace, Today, 200, ownerId: null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await CurrentAsync()).StudiedMinutes, Is.EqualTo(60));
            Assert.That((await CurrentAsync(UserB)).StudiedMinutes, Is.EqualTo(100));
        }
    }

    [Test]
    public async Task Progress_FollowsTheSessionHistory()
    {
        AddGoal(ThisWeek, 120);
        AddGoal(LastWeek, 120);
        var sessions = new StudySessionService(context);

        await sessions.CreateAsync(new StudySessionFormViewModel { StudyPlaceId = place, Date = Today, DurationMinutes = 90 }, UserA);
        var afterCreate = await BothAsync();
        var id = (await context.StudySessions.AsNoTracking().SingleAsync()).Id;

        await sessions.UpdateAsync(new StudySessionEditViewModel { Id = id, StudyPlaceId = place, Date = Today, DurationMinutes = 150 }, UserA);
        var afterLonger = await BothAsync();

        await sessions.UpdateAsync(new StudySessionEditViewModel { Id = id, StudyPlaceId = place, Date = LastWeek, DurationMinutes = 150 }, UserA);
        var afterMove = await BothAsync();

        await sessions.DeleteAsync(id, UserA);
        var afterDelete = await BothAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterCreate, Is.EqualTo((90L, 0L)));
            Assert.That(afterLonger, Is.EqualTo((150L, 0L)));
            Assert.That(afterMove, Is.EqualTo((0L, 150L)));
            Assert.That(afterDelete, Is.EqualTo((0L, 0L)));
        }
    }

    [Test]
    public async Task ChangingTheTarget_ChangesTheProgress()
    {
        var id = AddGoal(ThisWeek, 120);
        database.AddSession(place, Today, 120);

        await goals.UpdateAsync(id, 480, UserA);
        var goal = await CurrentAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goal.Percentage, Is.EqualTo(25));
            Assert.That(goal.IsAchieved, Is.False);
            Assert.That(goal.Remaining, Is.EqualTo("6 h"));
        }
    }

    [Test]
    public async Task EveryPage_ShowsTheStudyTimeOfItsOwnWeeks()
    {
        // The goal of the week that is n weeks ago has n * 5 minutes of study.
        for (var week = 1; week <= 12; week++)
        {
            AddGoal(ThisWeek.AddDays(-7 * week), 30);
            database.AddSession(place, ThisWeek.AddDays(-7 * week), week * 5);
        }

        var first = await OthersAsync();
        var second = await OthersAsync(page: 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Select(g => g.StudiedMinutes), Is.EqualTo(new long[] { 5, 10, 15, 20, 25, 30, 35, 40, 45, 50 }));
            Assert.That(second.Select(g => g.StudiedMinutes), Is.EqualTo(new long[] { 55, 60 }));
        }
    }

    [TestCase(1)]
    [TestCase(30)]
    public async Task Overview_UsesTheSameNumberOfQueries(int weeks)
    {
        for (var week = 0; week < weeks; week++)
        {
            AddGoal(ThisWeek.AddDays(-7 * week), 60);
            database.AddSession(place, ThisWeek.AddDays(-7 * week), 30);
        }

        var counter = new QueryCounter();
        using var counted = database.CreateContext(counter);

        await new StudyGoalService(counted, clock).GetOverviewAsync(UserA, 1);

        // The current goal, the count of the other weeks and one page of them.
        Assert.That(counter.Count, Is.EqualTo(3));
    }

    private async Task<StudyGoalListItemViewModel> CurrentAsync(string userId = UserA)
        => (await goals.GetOverviewAsync(userId, 1)).CurrentGoal!;

    private async Task<IReadOnlyList<StudyGoalListItemViewModel>> OthersAsync(int page = 1)
        => (await goals.GetOverviewAsync(UserA, page)).Goals;

    // The study time of this week and of the last one.
    private async Task<(long, long)> BothAsync()
    {
        var overview = await goals.GetOverviewAsync(UserA, 1);

        return (overview.CurrentGoal!.StudiedMinutes, overview.Goals.Single().StudiedMinutes);
    }

    private int AddGoal(DateOnly week, int minutes, string userId = UserA)
    {
        using var other = database.CreateContext();
        var goal = new StudyGoal { UserId = userId, WeekStartDate = week, TargetMinutes = minutes };
        other.StudyGoals.Add(goal);
        other.SaveChanges();

        return goal.Id;
    }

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
