using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyGoals;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class StudyGoalServiceTests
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

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        clock = new FixedTimeProvider(Today);
        goals = new StudyGoalService(context, clock);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [TestCase("2026-12-14")]
    [TestCase("2026-12-16")]
    [TestCase("2026-12-20")]
    public async Task Create_StoresTheMondayOfTheChosenWeek(string date)
    {
        var result = await goals.CreateAsync(Form(DateOnly.Parse(date), 10, 30), UserA);

        var stored = await StoredAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(stored.Single().WeekStartDate, Is.EqualTo(ThisWeek));
            Assert.That(stored.Single().TargetMinutes, Is.EqualTo(630));
            Assert.That(stored.Single().UserId, Is.EqualTo(UserA));
        }
    }

    [TestCase("2026-12-13", StudyGoalChangeResult.PastWeek)]
    [TestCase("2026-12-07", StudyGoalChangeResult.PastWeek)]
    [TestCase("0001-01-01", StudyGoalChangeResult.PastWeek)]
    [TestCase("2026-12-21", StudyGoalChangeResult.Success)]
    [TestCase("9999-12-26", StudyGoalChangeResult.Success)]
    [TestCase("9999-12-27", StudyGoalChangeResult.UnsupportedDate)]
    [TestCase("9999-12-31", StudyGoalChangeResult.UnsupportedDate)]
    public async Task Create_AcceptsTheCurrentAndLaterWeeksOnly(string date, StudyGoalChangeResult expected)
    {
        var result = await goals.CreateAsync(Form(DateOnly.Parse(date)), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(expected));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(expected == StudyGoalChangeResult.Success ? 1 : 0));
        }
    }

    [TestCase("2027-01-03", "2026-12-28")]
    [TestCase("2027-01-04", "2027-01-04")]
    [TestCase("2028-02-29", "2028-02-28")]
    public async Task Create_HandlesNewYearAndLeapYears(string date, string monday)
    {
        clock.Today = new DateOnly(2026, 12, 30);

        await goals.CreateAsync(Form(DateOnly.Parse(date)), UserA);

        Assert.That((await StoredAsync()).Single().WeekStartDate, Is.EqualTo(DateOnly.Parse(monday)));
    }

    [Test]
    public async Task Create_AllowsOneGoalForEachWeek()
    {
        await goals.CreateAsync(Form(ThisWeek), UserA);

        var sameWeek = await goals.CreateAsync(Form(Today.AddDays(4)), UserA);
        var nextWeek = await goals.CreateAsync(Form(NextWeek), UserA);
        var otherUser = await goals.CreateAsync(Form(ThisWeek), UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sameWeek, Is.EqualTo(StudyGoalChangeResult.DuplicateWeek));
            Assert.That(nextWeek, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(otherUser, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(3));
        }
    }

    [Test]
    public async Task Create_WhenAnotherRequestSavesFirst_ReportsTheDuplicate()
    {
        using var racing = database.CreateContext(new BeforeSave(() => AddGoal(ThisWeek, 100)));
        var service = new StudyGoalService(racing, clock);

        var result = await service.CreateAsync(Form(ThisWeek, 9), UserA);
        var afterwards = await service.CreateAsync(Form(NextWeek), UserA);

        var stored = await StoredAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyGoalChangeResult.DuplicateWeek));
            // The refused goal is forgotten, so the context can still be used.
            Assert.That(afterwards, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(stored.Where(g => g.WeekStartDate == ThisWeek).Single().TargetMinutes, Is.EqualTo(100));
        }
    }

    [Test]
    public void Create_DoesNotHideOtherDatabaseErrors()
    {
        // Zero minutes are refused by the database, and there is no goal of that week to blame.
        Assert.That(async () => await goals.CreateAsync(Form(ThisWeek, 0, 0), UserA), Throws.InstanceOf<DbUpdateException>());
    }

    [TestCase("")]
    [TestCase(null)]
    public void Create_WithoutAUser_IsRefused(string? userId)
    {
        Assert.That(async () => await goals.CreateAsync(Form(ThisWeek), userId!), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public async Task Get_GivesTheStatusOfTheWeek()
    {
        var past = AddGoal(LastWeek);
        var current = AddGoal(ThisWeek);
        var upcoming = AddGoal(NextWeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await goals.GetAsync(past, UserA))!.Status, Is.EqualTo(StudyGoalStatus.Past));
            Assert.That((await goals.GetAsync(current, UserA))!.Status, Is.EqualTo(StudyGoalStatus.Current));
            Assert.That((await goals.GetAsync(upcoming, UserA))!.Status, Is.EqualTo(StudyGoalStatus.Upcoming));
        }
    }

    [Test]
    public async Task GoalsOfOthersAndMissingGoals_AreNotFound()
    {
        var id = AddGoal(ThisWeek, 120);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await goals.GetAsync(id, UserB), Is.Null);
            Assert.That(await goals.GetAsync(999, UserA), Is.Null);
            Assert.That(await goals.UpdateAsync(id, 600, UserB), Is.EqualTo(StudyGoalChangeResult.NotFound));
            Assert.That(await goals.UpdateAsync(999, 600, UserA), Is.EqualTo(StudyGoalChangeResult.NotFound));
            Assert.That(await goals.DeleteAsync(id, UserB), Is.EqualTo(StudyGoalChangeResult.NotFound));
            Assert.That(await goals.DeleteAsync(999, UserA), Is.EqualTo(StudyGoalChangeResult.NotFound));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(120));
        }
    }

    [TestCase("2026-12-14")]
    [TestCase("2027-03-01")]
    public async Task CurrentAndUpcomingGoals_CanBeChangedAndDeleted(string week)
    {
        var id = AddGoal(DateOnly.Parse(week), 120);

        var updated = await goals.UpdateAsync(id, 600, UserA);
        var stored = (await StoredAsync()).Single();
        var deleted = await goals.DeleteAsync(id, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(updated, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(stored.TargetMinutes, Is.EqualTo(600));
            Assert.That(stored.WeekStartDate, Is.EqualTo(DateOnly.Parse(week)));
            Assert.That(deleted, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task PastGoals_AreReadOnly()
    {
        var id = AddGoal(LastWeek, 120);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await goals.UpdateAsync(id, 600, UserA), Is.EqualTo(StudyGoalChangeResult.PastWeek));
            Assert.That(await goals.DeleteAsync(id, UserA), Is.EqualTo(StudyGoalChangeResult.PastWeek));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(120));
        }
    }

    [Test]
    public async Task AGoal_BecomesReadOnlyWhenItsWeekEnds()
    {
        await goals.CreateAsync(Form(ThisWeek), UserA);
        var id = (await StoredAsync()).Single().Id;

        clock.Today = new DateOnly(2026, 12, 20);
        var onSunday = await goals.UpdateAsync(id, 300, UserA);
        clock.Today = new DateOnly(2026, 12, 21);
        var onMonday = await goals.UpdateAsync(id, 400, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(onSunday, Is.EqualTo(StudyGoalChangeResult.Success));
            Assert.That(onMonday, Is.EqualTo(StudyGoalChangeResult.PastWeek));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(300));
        }
    }

    [Test]
    public async Task Delete_KeepsTheStudySessions()
    {
        var place = database.AddPlace("Atrium").Id;
        database.AddSession(place, Today);
        var id = AddGoal(ThisWeek);

        await goals.DeleteAsync(id, UserA);

        Assert.That(await context.StudySessions.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Overview_ShowsTheCurrentGoalApartFromTheOthers()
    {
        AddGoal(ThisWeek, 90);
        AddGoal(LastWeek);
        AddGoal(NextWeek);
        AddGoal(NextWeek.AddDays(7));
        AddGoal(ThisWeek, userId: UserB);

        var overview = await goals.GetOverviewAsync(UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(overview.CurrentWeekStart, Is.EqualTo(ThisWeek));
            Assert.That(overview.CurrentWeekEnd, Is.EqualTo(new DateOnly(2026, 12, 20)));
            Assert.That(overview.CurrentGoal!.TargetMinutes, Is.EqualTo(90));
            Assert.That(overview.CurrentGoal.Status, Is.EqualTo(StudyGoalStatus.Current));
            Assert.That(overview.Goals.Select(g => g.WeekStartDate), Is.EqualTo(new[] { NextWeek.AddDays(7), NextWeek, LastWeek }));
            Assert.That(overview.Goals.Select(g => g.Status), Is.EqualTo(new[] { StudyGoalStatus.Upcoming, StudyGoalStatus.Upcoming, StudyGoalStatus.Past }));
            Assert.That(overview.HasGoals, Is.True);
        }
    }

    [TestCase(1, 1, 10)]
    [TestCase(2, 2, 10)]
    [TestCase(3, 3, 3)]
    [TestCase(99, 3, 3)]
    [TestCase(-4, 1, 10)]
    public async Task Overview_SplitsTheOtherWeeksIntoPages(int requested, int page, int count)
    {
        AddGoal(ThisWeek);

        // Added from the latest week, so that the order cannot come from the insertion order.
        for (var week = 23; week >= 1; week--)
        {
            AddGoal(ThisWeek.AddDays(-7 * week));
        }

        var overview = await goals.GetOverviewAsync(UserA, requested);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(overview.Pagination.CurrentPage, Is.EqualTo(page));
            Assert.That(overview.Pagination.TotalItems, Is.EqualTo(23));
            Assert.That(overview.Goals, Has.Count.EqualTo(count));
            Assert.That(overview.Goals[0].WeekStartDate, Is.EqualTo(ThisWeek.AddDays(-7 * (1 + 10 * (page - 1)))));
            Assert.That(overview.CurrentGoal, Is.Not.Null);
        }
    }

    [Test]
    public async Task Overview_WithoutGoals_IsEmpty()
    {
        AddGoal(ThisWeek, userId: UserB);

        var overview = await goals.GetOverviewAsync(UserA, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(overview.HasGoals, Is.False);
            Assert.That(overview.CurrentGoal, Is.Null);
            Assert.That(overview.Goals, Is.Empty);
        }
    }

    // The database keeps the rules even for data that does not go through the service.
    [TestCase("2026-12-15", 60)]
    [TestCase("2026-12-20", 60)]
    [TestCase("2026-12-14", 4)]
    [TestCase("2026-12-14", 10081)]
    [TestCase("2026-12-14", -5)]
    public void Database_RefusesBrokenGoals(string week, int minutes)
    {
        Assert.That(() => AddGoal(DateOnly.Parse(week), minutes), Throws.InstanceOf<DbUpdateException>());
    }

    [TestCase("0001-01-01", 5)]
    [TestCase("1899-12-25", 60)]
    [TestCase("2026-12-14", 10080)]
    public void Database_AcceptsMondaysWithinTheLimits(string week, int minutes)
    {
        Assert.That(() => AddGoal(DateOnly.Parse(week), minutes), Throws.Nothing);
    }

    [Test]
    public void Database_RefusesASecondGoalOfTheSameWeek()
    {
        AddGoal(ThisWeek);

        Assert.That(() => AddGoal(ThisWeek), Throws.InstanceOf<DbUpdateException>());
    }

    [Test]
    public async Task DeletingAUser_RemovesTheirGoals()
    {
        AddGoal(ThisWeek);
        AddGoal(ThisWeek, userId: UserB);

        await context.Users.Where(u => u.Id == UserA).ExecuteDeleteAsync();

        Assert.That((await StoredAsync()).Single().UserId, Is.EqualTo(UserB));
    }

    private static StudyGoalFormViewModel Form(DateOnly date, int hours = 5, int minutes = 0)
        => new() { Date = date, Hours = hours, Minutes = minutes };

    private int AddGoal(DateOnly week, int minutes = 300, string userId = UserA)
    {
        using var other = database.CreateContext();
        var goal = new StudyGoal { UserId = userId, WeekStartDate = week, TargetMinutes = minutes };
        other.StudyGoals.Add(goal);
        other.SaveChanges();

        return goal.Id;
    }

    private async Task<List<StudyGoal>> StoredAsync()
    {
        using var other = database.CreateContext();

        return await other.StudyGoals.ToListAsync();
    }

    // Runs an action once, between the checks of the service and its save.
    private sealed class BeforeSave : SaveChangesInterceptor
    {
        private Action? action;

        public BeforeSave(Action action)
        {
            this.action = action;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var pending = action;
            action = null;
            pending?.Invoke();

            return ValueTask.FromResult(result);
        }
    }
}
