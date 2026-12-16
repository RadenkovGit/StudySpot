using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyGoals;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class StudyGoalTests
{
    // A Wednesday, so the current week is 14-20 December 2026.
    private static readonly DateOnly Today = new(2026, 12, 16);
    private static readonly DateOnly ThisWeek = new(2026, 12, 14);
    private static readonly DateOnly NextWeek = new(2026, 12, 21);
    private static readonly DateOnly LastWeek = new(2026, 12, 7);

    private FixedTimeProvider clock = null!;
    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;
    private string userA = null!;
    private string userB = null!;

    [SetUp]
    public async Task SetUp()
    {
        clock = new FixedTimeProvider(Today);
        application = new StudySpotApplication { Clock = clock };
        userA = await AddUserAsync("anna");
        userB = await AddUserAsync("boris");

        anonymous = application.CreateAnonymousClient();
        clientA = await application.CreateClientForAsync("anna");
        clientB = await application.CreateClientForAsync("boris");
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        clientA.Dispose();
        clientB.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task AGoal_CanBeCreatedEditedAndDeleted()
    {
        var empty = await clientA.GetStringAsync("/StudyGoals");
        using var created = await CreateAsync(clientA, "2026-12-18", "10", "30");
        var afterCreate = await clientA.GetStringAsync(Location(created));

        var id = (await StoredAsync()).Single().Id;
        var editForm = await clientA.GetStringAsync($"/StudyGoals/Edit/{id}");
        using var edited = await PostAsync(clientA, $"/StudyGoals/Edit/{id}", Target("12", "0"));
        var afterEdit = await clientA.GetStringAsync(Location(edited));

        var confirmation = await clientA.GetStringAsync($"/StudyGoals/Delete/{id}");
        var stillThere = await StoredAsync();
        using var deleted = await PostAsync(clientA, $"/StudyGoals/Delete/{id}");
        var afterDelete = await clientA.GetStringAsync(Location(deleted));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(empty, Does.Contain("You have not set any study goals yet.").And.Contain("href=\"/StudyGoals/Create\""));

            Assert.That(Location(created), Is.EqualTo("/StudyGoals"));
            Assert.That(afterCreate, Does.Contain("Your study goal was created.").And.Contain("<strong>10 h 30 min</strong>"));
            Assert.That(afterCreate, Does.Contain("2026-12-14").And.Contain("2026-12-20").And.Contain("Current</span>"));
            Assert.That(afterCreate, Does.Contain($"href=\"/StudyGoals/Edit/{id}\"").And.Contain($"href=\"/StudyGoals/Delete/{id}\""));

            Assert.That(editForm, Does.Contain("2026-12-14").And.Contain("value=\"10\"").And.Contain("value=\"30\""));
            Assert.That(editForm, Does.Not.Contain("name=\"Date\"").And.Contain("__RequestVerificationToken"));
            Assert.That(afterEdit, Does.Contain("Your study goal was updated.").And.Contain("<strong>12 h</strong>"));

            Assert.That(confirmation, Does.Contain("Are you sure").And.Contain("12 h").And.Contain("2026-12-20"));
            Assert.That(stillThere, Has.Count.EqualTo(1));
            Assert.That(afterDelete, Does.Contain("Your study goal was deleted.").And.Contain("You have not set any study goals yet."));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task CreateForm_StartsWithTheCurrentWeek()
    {
        var form = await clientA.GetStringAsync("/StudyGoals/Create");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("value=\"2026-12-16\"").And.Contain("min=\"2026-12-14\"").And.Contain("max=\"9999-12-26\""));
            Assert.That(form, Does.Contain("Week: 2026-12-14 to 2026-12-20"));
            Assert.That(form, Does.Contain("data-val-required=\"Please choose a date in the week.\""));
            Assert.That(form, Does.Contain("data-val-range-max=\"168\"").And.Contain("data-val-range-max=\"59\""));
            Assert.That(form, Does.Contain("data-val-goaltotal-max=\"10080\"").And.Contain("study-goal-form.js"));
            // The limits of the inputs themselves use the same messages as the server.
            Assert.That(form, Does.Contain($"data-msg-max=\"{StudyGoalTargetViewModel.HoursError}\""));
            Assert.That(form, Does.Contain($"data-msg-max=\"{StudyGoalTargetViewModel.MinutesError}\""));
        }
    }

    [TestCase("0", "5", 5)]
    [TestCase("168", "0", 10080)]
    public async Task TheLimitsOfTheTarget_AreAccepted(string hours, string minutes, int total)
    {
        using var response = await CreateAsync(clientA, "2026-12-16", hours, minutes);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(total));
        }
    }

    [TestCase("", "5", "0", "Please choose a date in the week.")]
    [TestCase("abc", "5", "0", "is not valid for Week")]
    [TestCase("2026-02-30", "5", "0", "is not valid for Week")]
    [TestCase("2026-12-13", "5", "0", "You cannot create a goal for a past week.")]
    [TestCase("9999-12-31", "5", "0", "Please choose an earlier date.")]
    [TestCase("2026-12-16", "", "0", "Please enter the hours")]
    [TestCase("2026-12-16", "5", "", "Please enter the minutes")]
    [TestCase("2026-12-16", "-1", "0", "The hours must be between 0 and 168.")]
    [TestCase("2026-12-16", "169", "0", "The hours must be between 0 and 168.")]
    [TestCase("2026-12-16", "5", "-10", "The minutes must be between 0 and 59.")]
    [TestCase("2026-12-16", "5", "60", "The minutes must be between 0 and 59.")]
    [TestCase("2026-12-16", "0", "4", "The total target must be between 5 minutes and 168 hours.")]
    [TestCase("2026-12-16", "168", "1", "The total target must be between 5 minutes and 168 hours.")]
    [TestCase("2026-12-16", "five", "0", "is not valid for Hours")]
    [TestCase("2026-12-16", "99999999999", "0", "is not valid for Hours")]
    public async Task InvalidValues_AreExplainedAndNothingIsSaved(string date, string hours, string minutes, string message)
    {
        using var response = await CreateAsync(clientA, date, hours, minutes);
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(WebUtility.HtmlDecode(page), Does.Contain(message));
            Assert.That(page, Does.Contain("min=\"2026-12-14\""));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task FailedForm_KeepsTheEnteredValuesAndShowsEveryProblem()
    {
        using var response = await CreateAsync(clientA, "2026-12-01", "200", "45");
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("You cannot create a goal for a past week.").And.Contain("The hours must be between 0 and 168."));
            Assert.That(page, Does.Contain("value=\"2026-12-01\"").And.Contain("value=\"200\"").And.Contain("value=\"45\""));
            Assert.That(page, Does.Contain("Week: 2026-11-30 to 2026-12-06"));
        }
    }

    [Test]
    public async Task ASecondGoalOfTheWeek_IsRejected()
    {
        using var first = await CreateAsync(clientA, "2026-12-14", "5", "0");

        using var second = await CreateAsync(clientA, "2026-12-20", "7", "0");
        var page = await second.Content.ReadAsStringAsync();
        using var otherUser = await CreateAsync(clientB, "2026-12-16", "8", "0");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("You already have a goal for the week 2026-12-14 to 2026-12-20."));
            Assert.That(page, Does.Contain("value=\"7\""));
            Assert.That(otherUser.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await StoredAsync()).Select(g => g.TargetMinutes), Is.EquivalentTo(new[] { 300, 480 }));
        }
    }

    [Test]
    public async Task ExtraFields_CannotChooseTheOwnerTheWeekOrTheId()
    {
        var other = await AddGoalAsync(userB, NextWeek, 100);
        var extra = new Dictionary<string, string>
        {
            ["UserId"] = userB,
            ["Id"] = other.ToString(),
            ["WeekStartDate"] = "2027-06-07",
            ["TargetMinutes"] = "9999"
        };

        using var created = await PostAsync(clientA, "/StudyGoals/Create", With(extra, ("Date", "2026-12-16"), ("Hours", "1"), ("Minutes", "0")));
        var own = (await StoredAsync()).Single(g => g.UserId == userA);
        using var edited = await PostAsync(clientA, $"/StudyGoals/Edit/{own.Id}", With(extra, ("Date", "2027-06-09"), ("Hours", "2"), ("Minutes", "0")));

        var stored = await StoredAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(own.WeekStartDate, Is.EqualTo(ThisWeek));
            Assert.That(own.TargetMinutes, Is.EqualTo(60));
            Assert.That(stored.Single(g => g.Id == own.Id).WeekStartDate, Is.EqualTo(ThisWeek));
            Assert.That(stored.Single(g => g.Id == own.Id).TargetMinutes, Is.EqualTo(120));
            Assert.That(stored.Single(g => g.Id == other).TargetMinutes, Is.EqualTo(100));
            Assert.That(stored, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task GoalsOfAnotherUser_AreNotFoundAndNotListed()
    {
        var id = await AddGoalAsync(userA, ThisWeek, 637);
        var fields = Target("1", "0");

        using var editPage = await clientB.GetAsync($"/StudyGoals/Edit/{id}");
        using var deletePage = await clientB.GetAsync($"/StudyGoals/Delete/{id}");
        using var edit = await PostAsync(clientB, $"/StudyGoals/Edit/{id}", fields);
        using var delete = await PostAsync(clientB, $"/StudyGoals/Delete/{id}");
        var list = await clientB.GetStringAsync("/StudyGoals");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editPage.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(deletePage.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(edit.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(list, Does.Contain("You have not set any study goals yet.").And.Not.Contain("10 h 37 min"));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(637));
        }
    }

    [TestCase("/StudyGoals/Edit")]
    [TestCase("/StudyGoals/Edit/abc")]
    [TestCase("/StudyGoals/Edit/999999")]
    [TestCase("/StudyGoals/Edit/-1")]
    [TestCase("/StudyGoals/Delete")]
    [TestCase("/StudyGoals/Delete/abc")]
    [TestCase("/StudyGoals/Delete/99999999999")]
    public async Task MissingAndMalformedIds_AreNotFound(string url)
    {
        using var get = await clientA.GetAsync(url);
        using var post = await PostAsync(clientA, url, Target("1", "0"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
    }

    [Test]
    public async Task PastGoals_AreShownButCannotBeChanged()
    {
        var id = await AddGoalAsync(userA, LastWeek, 240);

        var list = await clientA.GetStringAsync("/StudyGoals");
        using var editPage = await clientA.GetAsync($"/StudyGoals/Edit/{id}");
        using var deletePage = await clientA.GetAsync($"/StudyGoals/Delete/{id}");
        using var edit = await PostAsync(clientA, $"/StudyGoals/Edit/{id}", Target("1", "0"));
        using var delete = await PostAsync(clientA, $"/StudyGoals/Delete/{id}");
        var afterRefusal = await clientA.GetStringAsync(Location(delete));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(list, Does.Contain("Missed</span>").And.Contain("2026-12-07").And.Contain("2026-12-13"));
            Assert.That(TextOf(list), Does.Contain("0 min of 4 h"));
            Assert.That(list, Does.Not.Contain("/StudyGoals/Edit/").And.Not.Contain("/StudyGoals/Delete/"));
            Assert.That(list, Does.Contain("You have no goal for this week."));
            foreach (var response in new[] { editPage, deletePage, edit, delete })
            {
                Assert.That(Location(response), Is.EqualTo("/StudyGoals"));
            }

            Assert.That(afterRefusal, Does.Contain("Goals of past weeks cannot be changed or deleted."));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(240));
        }
    }

    [Test]
    public async Task AFormOpenedBeforeTheWeekEnded_IsRefused()
    {
        var id = await AddGoalAsync(userA, ThisWeek, 240);
        await clientA.GetStringAsync($"/StudyGoals/Edit/{id}");

        clock.Today = NextWeek;
        using var edit = await PostAsync(clientA, $"/StudyGoals/Edit/{id}", Target("1", "0"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(edit), Is.EqualTo("/StudyGoals"));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(240));
        }
    }

    [Test]
    public async Task InvalidEdit_KeepsTheValuesAndTheWeek()
    {
        var id = await AddGoalAsync(userA, NextWeek, 240);

        using var response = await PostAsync(clientA, $"/StudyGoals/Edit/{id}", Target("3", "75"));
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("The minutes must be between 0 and 59.").And.Contain("value=\"75\""));
            Assert.That(page, Does.Contain("2026-12-21").And.Contain("2026-12-27").And.Contain($"action=\"/StudyGoals/Edit/{id}\""));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(240));
        }
    }

    [TestCase("/StudyGoals")]
    [TestCase("/StudyGoals/Create")]
    [TestCase("/StudyGoals/Edit/1")]
    [TestCase("/StudyGoals/Delete/1")]
    public async Task Anonymous_IsSentToTheSignInPage(string url)
    {
        using var get = await anonymous.GetAsync(url);

        Assert.That(Location(get), Does.Contain("/Account/Login"));
    }

    [TestCase("/StudyGoals/Create")]
    [TestCase("/StudyGoals/Edit/1")]
    [TestCase("/StudyGoals/Delete/1")]
    public async Task AnonymousChanges_AreSentToTheSignInPage(string url)
    {
        using var response = await anonymous.PostAsync(url, new FormUrlEncodedContent(Target("1", "0")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Does.Contain("/Account/Login"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task Navigation_ShowsGoalsToSignedInUsersOnly()
    {
        var forUser = await clientA.GetStringAsync("/");
        var forVisitor = await anonymous.GetStringAsync("/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forUser, Does.Contain("href=\"/StudyGoals\""));
            Assert.That(forVisitor, Does.Not.Contain("href=\"/StudyGoals\""));
        }
    }

    [TestCase("/StudyGoals/Create")]
    [TestCase("/StudyGoals/Edit/{0}")]
    [TestCase("/StudyGoals/Delete/{0}")]
    public async Task ChangesWithoutAnAntiForgeryToken_AreRefused(string url)
    {
        var id = await AddGoalAsync(userA, ThisWeek, 240);
        var fields = With(Target("1", "0"), ("Date", "2027-01-05"));

        using var response = await clientA.PostAsync(string.Format(url, id), new FormUrlEncodedContent(fields));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await StoredAsync()).Single().TargetMinutes, Is.EqualTo(240));
        }
    }

    [Test]
    public async Task OtherWeeks_AreListedInPagesFromTheLatest()
    {
        await AddGoalAsync(userA, ThisWeek, 60);

        for (var week = 1; week <= 12; week++)
        {
            await AddGoalAsync(userA, ThisWeek.AddDays(7 * week), 60);
        }

        var first = await clientA.GetStringAsync("/StudyGoals");
        var second = await clientA.GetStringAsync("/StudyGoals?page=2");
        var broken = await clientA.GetStringAsync("/StudyGoals?page=abc");

        using (Assert.EnterMultipleScope())
        {
            // The current goal is above the list on every page.
            Assert.That(WeekStarts(first), Has.Count.EqualTo(11));
            Assert.That(WeekStarts(first).Take(3), Is.EqualTo(new[] { "2026-12-14", "2027-03-08", "2027-03-01" }));
            Assert.That(WeekStarts(second), Is.EqualTo(new[] { "2026-12-14", "2026-12-28", "2026-12-21" }));
            Assert.That(WeekStarts(broken), Is.EqualTo(WeekStarts(first)));
            Assert.That(first, Does.Contain("href=\"/StudyGoals?page=2\"").And.Contain("Upcoming</span>"));
        }
    }

    [Test]
    public async Task DeletingAGoal_KeepsTheStudySessions()
    {
        using (var scope = application.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var place = new StudyPlace { Name = "Atrium", Location = "Main Street 1", PlaceTypeId = 1, OwnerId = userA };
            context.StudySessions.Add(new StudySession { StudyPlace = place, OwnerId = userA, Date = Today, DurationMinutes = 60 });
            await context.SaveChangesAsync();
        }

        var id = await AddGoalAsync(userA, ThisWeek, 240);
        using var response = await PostAsync(clientA, $"/StudyGoals/Delete/{id}");
        var history = await clientA.GetStringAsync("/StudySessions");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await StoredAsync(), Is.Empty);
            Assert.That(history, Does.Contain("<strong>1</strong> session"));
        }
    }

    [Test]
    public async Task CurrentGoal_ShowsTheProgressOfTheWeek()
    {
        await AddGoalAsync(userA, ThisWeek, 240);
        await AddSessionAsync(userA, ThisWeek, 45);
        await AddSessionAsync(userA, Today, 15);
        await AddSessionAsync(userB, Today, 500);

        var page = WebUtility.HtmlDecode(await clientA.GetStringAsync("/StudyGoals"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("Studied <strong>1 h</strong>").And.Contain("Target: <strong>4 h</strong>"));
            Assert.That(page, Does.Contain("3 h to go").And.Contain("<span>25%</span>").And.Not.Contain("Goal achieved!"));
            Assert.That(page, Does.Contain("role=\"progressbar\"").And.Contain("aria-label=\"Progress towards the goal of this week\""));
            Assert.That(page, Does.Contain("aria-valuenow=\"25\" aria-valuemin=\"0\" aria-valuemax=\"100\""));
            Assert.That(page, Does.Contain("aria-valuetext=\"25% of the target\"").And.Contain("style=\"width: 25%\""));
            Assert.That(page, Does.Contain("href=\"/StudySessions?from=2026-12-14&to=2026-12-16\""));
        }
    }

    [TestCase(240, "Goal achieved!", "extra")]
    [TestCase(180, "1 h extra.", "to go")]
    public async Task AReachedGoal_IsMarkedAndTheBarStaysFull(int target, string shown, string absent)
    {
        await AddGoalAsync(userA, ThisWeek, target);
        await AddSessionAsync(userA, Today, 240);

        var page = await clientA.GetStringAsync("/StudyGoals");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("Goal achieved!").And.Contain(shown).And.Not.Contain(absent));
            Assert.That(page, Does.Contain("aria-valuenow=\"100\"").And.Contain("style=\"width: 100%\"").And.Contain("bg-success"));
            Assert.That(page, Does.Contain("Studied <strong>4 h</strong>"));
        }
    }

    [Test]
    public async Task OtherWeeks_ShowResultsForPastGoalsAndPlansForUpcomingOnes()
    {
        await AddGoalAsync(userA, LastWeek, 60);
        await AddGoalAsync(userA, LastWeek.AddDays(-7), 120);
        await AddGoalAsync(userA, NextWeek, 300);
        await AddSessionAsync(userA, LastWeek.AddDays(6), 75);
        await AddSessionAsync(userA, LastWeek.AddDays(-7), 100);

        var page = WebUtility.HtmlDecode(await clientA.GetStringAsync("/StudyGoals"));
        var upcomingRow = Regex.Match(page, "<tr>(?:(?!</tr>).)*2026-12-21(?:(?!</tr>).)*</tr>", RegexOptions.Singleline).Value;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(page), Does.Contain("1 h 15 min of 1 h Achieved").And.Contain("1 h 40 min of 2 h Missed"));
            Assert.That(upcomingRow, Does.Contain("5 h planned").And.Contain("Upcoming</span>"));
            Assert.That(upcomingRow, Does.Not.Contain("Missed").And.Not.Contain("Achieved").And.Not.Contain("/StudySessions"));
            Assert.That(page, Does.Contain("href=\"/StudySessions?from=2026-12-07&to=2026-12-13\""));
            Assert.That(page, Does.Contain("href=\"/StudySessions?from=2026-11-30&to=2026-12-06\""));
        }
    }

    [TestCase("from=2026-12-14&to=2026-12-16", "<strong>2</strong> sessions", "<strong>1 h 30 min</strong> studied")]
    [TestCase("from=2026-12-07&to=2026-12-13", "<strong>1</strong> session", "<strong>40 min</strong> studied")]
    public async Task HistoryLinks_ShowTheSessionsThatWereCounted(string query, string count, string total)
    {
        await AddGoalAsync(userA, ThisWeek, 240);
        await AddGoalAsync(userA, LastWeek, 240);
        await AddSessionAsync(userA, LastWeek.AddDays(6), 40);
        await AddSessionAsync(userA, ThisWeek, 60);
        await AddSessionAsync(userA, Today, 30);

        var goals = WebUtility.HtmlDecode(await clientA.GetStringAsync("/StudyGoals"));
        var history = await clientA.GetStringAsync($"/StudySessions?{query}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goals, Does.Contain($"href=\"/StudySessions?{query}\""));
            Assert.That(history, Does.Contain(count).And.Contain(total));
        }
    }

    [Test]
    public async Task WithoutAGoalThisWeek_NoProgressIsShown()
    {
        await AddGoalAsync(userA, NextWeek, 240);
        await AddSessionAsync(userA, Today, 30);

        var page = await clientA.GetStringAsync("/StudyGoals");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("You have no goal for this week."));
            Assert.That(page, Does.Not.Contain("progressbar").And.Not.Contain("href=\"/StudySessions?"));
        }
    }

    private async Task AddSessionAsync(string userId, DateOnly date, int minutes)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var place = new StudyPlace { Name = "Atrium", Location = "Main Street 1", PlaceTypeId = 1, OwnerId = userId };
        context.StudySessions.Add(new StudySession { StudyPlace = place, OwnerId = userId, Date = date, DurationMinutes = minutes });
        await context.SaveChangesAsync();
    }

    private async Task<string> AddUserAsync(string name)
    {
        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test" };
        await users.CreateAsync(user);

        return user.Id;
    }

    private async Task<int> AddGoalAsync(string userId, DateOnly week, int minutes)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var goal = new StudyGoal { UserId = userId, WeekStartDate = week, TargetMinutes = minutes };
        context.StudyGoals.Add(goal);
        await context.SaveChangesAsync();

        return goal.Id;
    }

    private async Task<List<StudyGoal>> StoredAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.StudyGoals.AsNoTracking().ToListAsync();
    }

    private static Dictionary<string, string> Target(string hours, string minutes)
        => new() { ["Hours"] = hours, ["Minutes"] = minutes };

    private static Dictionary<string, string> With(Dictionary<string, string> fields, params (string Name, string Value)[] more)
    {
        var result = new Dictionary<string, string>(fields);

        foreach (var (name, value) in more)
        {
            result[name] = value;
        }

        return result;
    }

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, string date, string hours, string minutes)
        => PostAsync(client, "/StudyGoals/Create", With(Target(hours, minutes), ("Date", date)));

    // The visible text of the page, without the elements and the extra spaces.
    private static string TextOf(string html) => Regex.Replace(Regex.Replace(html, "<[^>]+>", " "), "\\s+", " ");

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    // The first date of each week on the page: of the current one and then of the listed ones.
    private static List<string> WeekStarts(string html)
        => Regex.Matches(html, "<span class=\"text-nowrap\">(\\d{4}-\\d{2}-\\d{2})</span> to").Select(m => m.Groups[1].Value).ToList();

    // Takes the token from a form that the signed-in user can always open.
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, Dictionary<string, string>? fields = null)
    {
        var form = await client.GetStringAsync("/StudyGoals/Create");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent((fields ?? new()).Append(new("__RequestVerificationToken", token))));
    }
}
