using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Statistics;
using StudySpot.ViewModels.StudyGoals;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

// The figures of the home page: the summary of the week and the current goal.
[TestFixture]
[Category("Database")]
public class HomeSummaryTests
{
    // A Wednesday, so the current week starts on 16 March 2026.
    private static readonly DateOnly Today = new(2026, 3, 18);
    private static readonly DateOnly Monday = new(2026, 3, 16);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private FixedTimeProvider clock = null!;
    private int place;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        clock = new FixedTimeProvider(Today);
        place = database.AddPlace("Atrium").Id;
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task WithoutSessionsAndGoal_TheWeekIsEmpty()
    {
        var week = await WeekAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(week.From, Is.EqualTo(Monday));
            Assert.That(week.To, Is.EqualTo(Today));
            Assert.That(week.SessionsCount, Is.Zero);
            Assert.That(week.TotalMinutes, Is.Zero);
            Assert.That(week.StudyDaysCount, Is.Zero);
            Assert.That(await GoalAsync(), Is.Null);
        }
    }

    [Test]
    public async Task TheWeek_IsFromMondayToTodayAndOnlyTheSessionsOfTheUser()
    {
        database.AddSession(place, Monday.AddDays(-1), 500);
        database.AddSession(place, Monday, 30);
        database.AddSession(place, Monday, 40);
        database.AddSession(place, Today, 50);
        database.AddSession(place, Today.AddDays(1), 500);
        database.AddSession(place, Today, 400, ownerId: UserB);
        database.AddSession(place, Today, 300, ownerId: null);
        AddGoal(Monday, 240);

        var week = await WeekAsync();
        var goal = await GoalAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(week.SessionsCount, Is.EqualTo(3));
            Assert.That(week.TotalMinutes, Is.EqualTo(120));
            Assert.That(week.StudyDaysCount, Is.EqualTo(2));
            Assert.That(goal!.StudiedMinutes, Is.EqualTo(120));
            Assert.That(goal.Percentage, Is.EqualTo(50));
        }
    }

    [TestCase("2026-03-16")]
    [TestCase("2026-03-22")]
    [TestCase("2026-01-01")]
    [TestCase("2024-03-03")]
    public async Task TheFigures_AreTheSameAsOnTheStatisticsAndGoalsPages(string today)
    {
        clock.Today = DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture);
        for (var offset = -9; offset <= 3; offset++)
        {
            database.AddSession(place, clock.Today.AddDays(offset), 30 + offset);
        }

        AddGoal(Common.CalendarWeek.StartOf(clock.Today), 100);

        var week = await WeekAsync();
        var goal = await GoalAsync();
        var statistics = await Statistics(context).GetAsync(StatisticsPeriod.ThisWeek, UserA);
        var overview = await Goals(context).GetOverviewAsync(UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((week.From, week.SessionsCount, week.TotalMinutes, week.StudyDaysCount),
                Is.EqualTo((statistics.From!.Value, statistics.SessionsCount, statistics.TotalMinutes, statistics.StudyDaysCount)));
            Assert.That((goal!.Id, goal.TargetMinutes, goal.StudiedMinutes),
                Is.EqualTo((overview.CurrentGoal!.Id, overview.CurrentGoal.TargetMinutes, overview.CurrentGoal.StudiedMinutes)));
            Assert.That(goal.StudiedMinutes, Is.EqualTo(week.TotalMinutes));
        }
    }

    [Test]
    public async Task TheGoalOfAnotherWeekOrUser_IsNotTheCurrentOne()
    {
        AddGoal(Monday.AddDays(-7), 60);
        AddGoal(Monday.AddDays(7), 60);
        AddGoal(Monday, 60, UserB);

        Assert.That(await GoalAsync(), Is.Null);
    }

    [Test]
    public async Task EachFigure_TakesOneQuery()
    {
        for (var day = 0; day < 40; day++)
        {
            database.AddSession(place, Today.AddDays(-day), 30);
        }

        AddGoal(Monday, 240);
        var counter = new QueryCounter();
        using var counted = database.CreateContext(counter);

        var week = await Statistics(counted).GetWeekSummaryAsync(UserA);
        var summary = counter.Count;

        counter.Commands.Clear();
        await Goals(counted).GetCurrentAsync(week, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(summary, Is.EqualTo(1));
            Assert.That(counter.Count, Is.EqualTo(1));
        }
    }

    private Task<WeekSummaryViewModel> WeekAsync() => Statistics(context).GetWeekSummaryAsync(UserA);

    private async Task<StudyGoalListItemViewModel?> GoalAsync()
        => await Goals(context).GetCurrentAsync(await WeekAsync(), UserA);

    private StudyStatisticsService Statistics(StudySpotDbContext used) => new(used, clock);

    private StudyGoalService Goals(StudySpotDbContext used) => new(used, clock);

    private void AddGoal(DateOnly week, int target, string userId = UserA)
    {
        using var writing = database.CreateContext();
        writing.StudyGoals.Add(new StudyGoal { UserId = userId, WeekStartDate = week, TargetMinutes = target });
        writing.SaveChanges();
    }
}
