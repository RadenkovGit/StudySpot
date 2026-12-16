using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class HomeOverviewTests
{
    // A Wednesday. It is in the past, so the history also accepts the dates of the links.
    private static readonly DateOnly Today = new(2026, 3, 18);
    private static readonly DateOnly Monday = new(2026, 3, 16);

    private readonly QueryCounter queries = new();

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private string userA = null!;
    private string userB = null!;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication { Clock = new FixedTimeProvider(Today), Interceptor = queries };
        userA = await AddUserAsync("anna");
        userB = await AddUserAsync("boris");

        anonymous = application.CreateAnonymousClient();
        clientA = await application.CreateClientForAsync("anna");
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        clientA.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task Visitors_SeeTheIntroductionWithoutAnyQuery()
    {
        await AddSessionAsync(userA, "Atrium", Today, 60);
        queries.Commands.Clear();

        var page = await anonymous.GetStringAsync("/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("log the study sessions you spend there").And.Contain("Your study places"));
            Assert.That(page, Does.Contain("href=\"/Account/Register\"").And.Contain("href=\"/Account/Login\""));
            Assert.That(page, Does.Not.Contain("Your overview").And.Not.Contain("Recent study sessions").And.Not.Contain("Atrium"));
            Assert.That(queries.Count, Is.Zero);
        }
    }

    [Test]
    public async Task SignedInUsers_SeeTheirOverviewInsteadOfTheIntroduction()
    {
        var page = await ReadAsync("/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("Your overview").And.Contain("This week").And.Contain("Weekly goal"));
            Assert.That(page, Does.Not.Contain("log the study sessions you spend there").And.Not.Contain("Your study places"));
        }
    }

    [Test]
    public async Task ANewAccount_IsOfferedTheFirstSteps()
    {
        var page = await ReadAsync("/");
        var text = TextOf(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("2026-03-16 to 2026-03-18 Study time 0 min Sessions 0 Study days 0"));
            Assert.That(text, Does.Contain("You have no goal for this week. Create a goal View goals"));
            Assert.That(text, Does.Contain("You have not recorded any study sessions yet. Record your first session"));
            Assert.That(page, Does.Not.Contain("progressbar").And.Not.Contain("View all sessions").And.Not.Contain("<table"));
        }
    }

    [TestCase("/StudySessions/Create", "Record a session")]
    [TestCase("/StudyPlaces", "Browse study places")]
    [TestCase("/Favorites", "View favorites")]
    [TestCase("/Statistics", "View statistics")]
    [TestCase("/StudyGoals", "View goals")]
    [TestCase("/StudyGoals/Create", "Create a goal")]
    [TestCase("/StudySessions", "View all sessions")]
    public async Task EveryLink_LeadsToItsPage(string url, string label)
    {
        await AddSessionAsync(userA, "Atrium", Today, 60);

        var page = await ReadAsync("/");
        using var target = await clientA.GetAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Match($"<a [^>]*href=\"{url}\">{label}</a>"));
            Assert.That(target.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [Test]
    public async Task SessionsWithoutAGoal_AreSummarized()
    {
        await AddSessionAsync(userA, "Atrium", Today, 75);

        var text = TextOf(await ReadAsync("/"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("Study time 1 h 15 min Sessions 1 Study days 1"));
            Assert.That(text, Does.Contain("You have no goal for this week."));
            Assert.That(text, Does.Contain("2026-03-18 Atrium 1 h 15 min"));
        }
    }

    [Test]
    public async Task AGoalWithoutSessions_ShowsNoProgress()
    {
        await AddGoalAsync(userA, 240);

        var page = await ReadAsync("/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(page), Does.Contain("Studied 0 min Target: 4 h 4 h to go 0% View goals"));
            Assert.That(page, Does.Contain("aria-valuenow=\"0\"").And.Not.Contain("Create a goal"));
        }
    }

    [TestCase(240, "Studied 1 h Target: 4 h 3 h to go 25%", "25")]
    [TestCase(60, "Studied 1 h Target: 1 h Goal achieved! 100%", "100")]
    [TestCase(45, "Studied 1 h Target: 45 min Goal achieved! 15 min extra. 133%", "100")]
    public async Task AGoal_ShowsTheSameProgressAsTheGoalsPage(int target, string progress, string bar)
    {
        await AddGoalAsync(userA, target);
        await AddSessionAsync(userA, "Atrium", Today, 60);

        var home = await ReadAsync("/");
        var goals = await ReadAsync("/StudyGoals");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(home), Does.Contain(progress));
            Assert.That(TextOf(goals), Does.Contain(progress));
            Assert.That(home, Does.Contain($"aria-valuenow=\"{bar}\"").And.Contain($"style=\"width: {bar}%\""));
        }
    }

    [Test]
    public async Task TheWeek_IsCountedAsOnTheStatisticsPage()
    {
        await AddGoalAsync(userA, 600);
        await AddSessionAsync(userA, "Atrium", Monday.AddDays(-1), 500);
        await AddSessionAsync(userA, "Atrium", Monday, 60);
        await AddSessionAsync(userA, "Atrium", Today, 45);
        await AddSessionAsync(userA, "Cafe", Today, 30);
        await AddSessionAsync(userA, "Cafe", Today.AddDays(1), 500);
        await AddSessionAsync(userB, "Library of B", Today, 400);
        await AddSessionAsync(null, "Old hall", Today, 300);

        var home = TextOf(await ReadAsync("/"));
        var statistics = TextOf(await ReadAsync("/Statistics"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(home, Does.Contain("Study time 2 h 15 min Sessions 3 Study days 2"));
            Assert.That(statistics, Does.Contain("Total study time 2 h 15 min Study sessions 3").And.Contain("Study days 2"));
            Assert.That(home, Does.Contain("Studied 2 h 15 min Target: 10 h"));
            Assert.That(home, Does.Not.Contain("Library of B").And.Not.Contain("Old hall"));
        }
    }

    [Test]
    public async Task TheFiveNewestSessions_AreListedFromTheNewest()
    {
        // Sessions of the same day are listed from the one that was recorded last.
        await AddSessionAsync(userA, "Sixth", Today.AddDays(-9), 10);
        await AddSessionAsync(userA, "Fifth", Today.AddDays(-8), 20);
        await AddSessionAsync(userA, "Second", Today.AddDays(-1), 50);
        await AddSessionAsync(userA, "Fourth", Today.AddDays(-2), 30);
        await AddSessionAsync(userA, "Third", Today.AddDays(-2), 40);
        await AddSessionAsync(userA, "First", Today, 60);
        await AddSessionAsync(userB, "Of another user", Today, 70);

        var page = await ReadAsync("/");
        var names = Regex.Matches(page, "href=\"/StudyPlaces/Details/\\d+\">([^<]*)</a>").Select(m => m.Groups[1].Value);

        Assert.That(names, Is.EqualTo(new[] { "First", "Second", "Third", "Fourth", "Fifth" }));
    }

    [TestCase("/")]
    [TestCase("/StudySessions")]
    public async Task ASessionAtAPlaceThatIsNoLongerVisible_IsShownWithoutThePlace(string url)
    {
        var hidden = await AddSessionAtPlaceOfAnotherAsync(75);

        var page = await ReadAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(page), Does.Contain("2026-03-18 A private place"));
            Assert.That(page, Does.Not.Contain("Secret attic"));
            Assert.That(page, Does.Not.Contain($"/StudyPlaces/Details/{hidden}").And.Not.Contain($"placeId={hidden}"));
            Assert.That(page, Does.Not.Contain($"value=\"{hidden}\""));
        }
    }

    [Test]
    public async Task TheFormsOfSuchASession_DoNotRevealThePlaceEither()
    {
        var hidden = await AddSessionAtPlaceOfAnotherAsync(75);
        var id = Regex.Match(await ReadAsync("/StudySessions"), @"/StudySessions/Delete/(\d+)").Groups[1].Value;

        var delete = await ReadAsync($"/StudySessions/Delete/{id}");
        var edit = await ReadAsync($"/StudySessions/Edit/{id}");
        using var filtered = await clientA.GetAsync($"/StudySessions?placeId={hidden}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(delete), Does.Contain("Place A private place").And.Contain("Duration 75 min"));
            foreach (var page in new[] { delete, edit })
            {
                Assert.That(page, Does.Not.Contain("Secret attic").And.Not.Contain($"value=\"{hidden}\""));
                Assert.That(page, Does.Not.Contain($"/StudyPlaces/Details/{hidden}"));
            }

            Assert.That(filtered.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
    }

    [Test]
    public async Task TheOverview_FollowsTheChangesOfSessions()
    {
        await AddGoalAsync(userA, 120);
        var place = await AddPlaceAsync(userA, "Atrium");

        using var created = await PostAsync("/StudySessions/Create", Session(place, "2026-03-18", "60"));
        var afterCreate = TextOf(await ReadAsync("/"));
        var id = Regex.Match(await clientA.GetStringAsync("/StudySessions"), @"/StudySessions/Edit/(\d+)").Groups[1].Value;

        using var edited = await PostAsync($"/StudySessions/Edit/{id}", Session(place, "2026-03-17", "150"));
        var afterEdit = TextOf(await ReadAsync("/"));

        using var deleted = await PostAsync($"/StudySessions/Delete/{id}", new Dictionary<string, string>());
        var afterDelete = TextOf(await ReadAsync("/"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterCreate, Does.Contain("Study time 1 h Sessions 1").And.Contain("1 h to go 50%").And.Contain("2026-03-18 Atrium 1 h"));
            Assert.That(afterEdit, Does.Contain("Study time 2 h 30 min Sessions 1").And.Contain("30 min extra.").And.Contain("2026-03-17 Atrium 2 h 30 min"));
            Assert.That(afterDelete, Does.Contain("Study time 0 min Sessions 0").And.Contain("0%").And.Contain("Record your first session"));
        }
    }

    [TestCase(1)]
    [TestCase(30)]
    public async Task TheNumberOfQueries_DoesNotGrowWithTheHistory(int sessions)
    {
        await AddGoalAsync(userA, 240);
        for (var day = 0; day < sessions; day++)
        {
            await AddSessionAsync(userA, $"Place {day}", Today.AddDays(-day), 30);
        }

        queries.Commands.Clear();

        await clientA.GetStringAsync("/");

        // The summary of the week, the goal and the newest sessions.
        Assert.That(queries.Count, Is.EqualTo(3));
    }

    // Both cards show the time of the week, but the sessions are added up only for one of them.
    [Test]
    public async Task TheTimeOfTheWeek_IsAddedUpOnlyOnce()
    {
        await AddGoalAsync(userA, 240);
        await AddSessionAsync(userA, "Atrium", Today, 60);
        queries.Commands.Clear();

        var page = TextOf(await ReadAsync("/"));

        var goalQuery = queries.Commands.Single(c => c.Contains("\"StudyGoals\""));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(queries.Commands.Sum(c => Regex.Matches(c, @"SUM\(", RegexOptions.IgnoreCase).Count), Is.EqualTo(1));
            Assert.That(goalQuery, Does.Not.Contain("StudySessions"));
            Assert.That(page, Does.Contain("Study time 1 h").And.Contain("Studied 1 h Target: 4 h"));
        }
    }

    private async Task<string> ReadAsync(string url) => WebUtility.HtmlDecode(await clientA.GetStringAsync(url));

    // The text that a reader sees, without the tags and the line breaks between them.
    private static string TextOf(string html)
    {
        var withoutScripts = Regex.Replace(html, "<script.*?</script>", " ", RegexOptions.Singleline);

        return Regex.Replace(Regex.Replace(withoutScripts, "<[^>]*>", " "), @"\s+", " ");
    }

    private static Dictionary<string, string> Session(int placeId, string date, string minutes) => new()
    {
        ["StudyPlaceId"] = placeId.ToString(),
        ["Date"] = date,
        ["DurationMinutes"] = minutes,
        ["Notes"] = string.Empty
    };

    // The token of any form of the signed-in user is accepted by the others.
    private async Task<HttpResponseMessage> PostAsync(string url, Dictionary<string, string> fields)
    {
        var form = await clientA.GetStringAsync("/StudySessions/Create");
        fields["__RequestVerificationToken"] =
            Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await clientA.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    private async Task<string> AddUserAsync(string name)
    {
        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = name, Email = $"{name}@example.com" };

        Assert.That((await users.CreateAsync(user)).Succeeded, Is.True);

        return user.Id;
    }

    // A place with the same name and owner is used again.
    private async Task<int> AddPlaceAsync(string? userId, string name)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var place = context.StudyPlaces.FirstOrDefault(p => p.OwnerId == userId && p.Name == name);

        if (place == null)
        {
            place = new StudyPlace { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = userId };
            context.StudyPlaces.Add(place);
            await context.SaveChangesAsync();
        }

        return place.Id;
    }

    private async Task AddSessionAsync(string? userId, string placeName, DateOnly date, int minutes)
        => await AddSessionAsync(userId, await AddPlaceAsync(userId, placeName), date, minutes);

    private async Task AddSessionAsync(string? userId, int placeId, DateOnly date, int minutes)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        context.StudySessions.Add(new StudySession { StudyPlaceId = placeId, OwnerId = userId, Date = date, DurationMinutes = minutes });
        await context.SaveChangesAsync();
    }

    // The application does not allow such a record, so it is made directly in the database.
    private async Task<int> AddSessionAtPlaceOfAnotherAsync(int minutes)
    {
        var hidden = await AddPlaceAsync(userB, "Secret attic");
        await AddSessionAsync(userA, hidden, Today, minutes);

        return hidden;
    }

    private async Task AddGoalAsync(string userId, int target)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        context.StudyGoals.Add(new StudyGoal { UserId = userId, WeekStartDate = Monday, TargetMinutes = target });
        await context.SaveChangesAsync();
    }
}
