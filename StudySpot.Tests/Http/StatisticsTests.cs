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
public class StatisticsTests
{
    // A Wednesday. It is in the past, so the history also accepts the dates of the links.
    private static readonly DateOnly Today = new(2026, 3, 18);

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private string userA = null!;
    private string userB = null!;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication { Clock = new FixedTimeProvider(Today) };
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

    [TestCase("/Statistics")]
    [TestCase("/Statistics?period=AllTime")]
    public async Task Anonymous_IsSentToTheSignInPage(string url)
    {
        using var response = await anonymous.GetAsync(url);

        Assert.That(response.Headers.Location?.ToString(), Does.Contain("/Account/Login"));
    }

    [Test]
    public async Task Navigation_ShowsStatisticsToSignedInUsersOnly()
    {
        var forUser = await clientA.GetStringAsync("/");
        var forVisitor = await anonymous.GetStringAsync("/");
        var statistics = await clientA.GetStringAsync("/Statistics");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forUser, Does.Contain("href=\"/Statistics\""));
            Assert.That(forVisitor, Does.Not.Contain("href=\"/Statistics\""));
            Assert.That(statistics, Does.Match("aria-current=\"page\" href=\"/Statistics\""));
        }
    }

    [Test]
    public async Task WithoutAnySessions_OnlyTheFirstStepIsOffered()
    {
        var page = await clientA.GetStringAsync("/Statistics");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("You have not recorded any study sessions yet."));
            Assert.That(page, Does.Contain("href=\"/StudySessions/Create\""));
            Assert.That(page, Does.Not.Contain("Total study time").And.Not.Contain("aria-label=\"Period\""));
        }
    }

    [Test]
    public async Task APeriodWithoutSessions_ShowsZerosAndOffersAllTime()
    {
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 1, 5), 60);

        var page = await ReadAsync("/Statistics");
        var text = TextOf(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("You have no study sessions in this period."));
            Assert.That(page, Does.Contain("href=\"/Statistics?period=AllTime\">See all time</a>"));
            Assert.That(text, Does.Contain("Total study time 0 min").And.Contain("Study sessions 0").And.Contain("Average session 0 min"));
            Assert.That(text, Does.Contain("Monday 0 min").And.Contain("Sunday 0 min"));
            Assert.That(page, Does.Not.Contain("Top places").And.Not.Contain("View sessions"));
            Assert.That(page, Does.Contain("style=\"width: 0%\""));
        }
    }

    [Test]
    public async Task ThisWeek_IsShownWithoutAChosenPeriod()
    {
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 3, 16), 60);
        await AddSessionAsync(userA, "Atrium", Today, 45);
        await AddSessionAsync(userA, "Cafe", Today, 30);
        await AddSessionAsync(userA, "Cafe", new DateOnly(2026, 3, 15), 500);
        await AddSessionAsync(userB, "Library of B", Today, 600);

        var page = await ReadAsync("/Statistics");
        var text = TextOf(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain("2026-03-16 to 2026-03-18"));
            Assert.That(text, Does.Contain("Total study time 2 h 15 min"));
            Assert.That(text, Does.Contain("Study sessions 3"));
            Assert.That(text, Does.Contain("Average session 45 min"));
            Assert.That(text, Does.Contain("Longest session 1 h"));
            Assert.That(text, Does.Contain("Study days 2"));
            Assert.That(text, Does.Contain("Study places 2"));
            Assert.That(text, Does.Contain("Atrium View sessions at Atrium 2 1 h 45 min 78%"));
            Assert.That(text, Does.Contain("Cafe View sessions at Cafe 1 30 min 22%"));
            Assert.That(text, Does.Contain("Monday 1 h Tuesday 0 min Wednesday 1 h 15 min"));
            Assert.That(page, Does.Contain("style=\"width: 80%\"").And.Contain("style=\"width: 100%\""));
            Assert.That(page, Does.Not.Contain("Library of B"));
            Assert.That(CurrentPeriod(page), Is.EqualTo("This week"));
        }
    }

    [TestCase("ThisWeek", "This week", "from=2026-03-16&to=2026-03-18", 1, "10 min")]
    [TestCase("ThisMonth", "This month", "from=2026-03-01&to=2026-03-18", 2, "30 min")]
    [TestCase("Last30Days", "Last 30 days", "from=2026-02-17&to=2026-03-18", 3, "1 h")]
    [TestCase("AllTime", "All time", "to=2026-03-18", 4, "1 h 40 min")]
    public async Task EachPeriod_LinksToTheSessionsThatWereCounted(string period, string label, string query, int count, string total)
    {
        await AddSessionAsync(userA, "Atrium", Today, 10);
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 3, 1), 20);
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 2, 17), 30);
        await AddSessionAsync(userA, "Atrium", new DateOnly(2000, 1, 1), 40);
        await AddSessionAsync(userA, "Atrium", Today.AddDays(1), 500);

        var page = await ReadAsync($"/Statistics?period={period}");
        var history = await ReadAsync($"/StudySessions?{query}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CurrentPeriod(page), Is.EqualTo(label));
            Assert.That(TextOf(page), Does.Contain($"Total study time {total} Study sessions {count}"));
            Assert.That(page, Does.Contain($"href=\"/StudySessions?{query}\">View sessions of this period</a>"));
            Assert.That(TextOf(history), Does.Contain($"{count} {(count == 1 ? "session" : "sessions")} · {total} studied"));
        }
    }

    [Test]
    public async Task ThePlaceLink_ShowsTheSessionsOfThatPlaceInThePeriod()
    {
        var place = await AddSessionAsync(userA, "Atrium", Today, 40);
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 3, 2), 50);
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 2, 2), 60);
        await AddSessionAsync(userA, "Cafe", Today, 70);
        var url = $"/StudySessions?placeId={place}&from=2026-03-01&to=2026-03-18";

        var page = await ReadAsync("/Statistics?period=ThisMonth");
        var history = await ReadAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain($"href=\"{url}\""));
            Assert.That(TextOf(page), Does.Contain("Atrium View sessions at Atrium 2 1 h 30 min"));
            Assert.That(TextOf(history), Does.Contain("2 sessions · 1 h 30 min studied"));
        }
    }

    [TestCase("")]
    [TestCase("period=")]
    [TestCase("period=Yesterday")]
    [TestCase("period=alltime")]
    [TestCase("period=3")]
    [TestCase("period=AllTime,ThisMonth")]
    [TestCase("period=AllTime&period=ThisMonth")]
    [TestCase("period=AllTime&period=AllTime")]
    public async Task APeriodThatIsNotUnderstood_IsTheCurrentWeek(string query)
    {
        await AddSessionAsync(userA, "Atrium", Today, 10);
        await AddSessionAsync(userA, "Atrium", new DateOnly(2026, 1, 1), 20);

        var page = await ReadAsync($"/Statistics?{query}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CurrentPeriod(page), Is.EqualTo("This week"));
            Assert.That(TextOf(page), Does.Contain("Total study time 10 min"));
        }
    }

    // Only possible for records changed outside of the application.
    [Test]
    public async Task APlaceThatTheUserCannotSee_IsNotNamedOrLinked()
    {
        var hidden = await AddSessionAsync(userB, "Secret attic", Today, 30);
        using (var scope = application.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            context.StudySessions.Add(new StudySession { StudyPlaceId = hidden, OwnerId = userA, Date = Today, DurationMinutes = 60 });
            await context.SaveChangesAsync();
        }

        var page = await ReadAsync("/Statistics");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextOf(page), Does.Contain("A private place 1 1 h 100%"));
            Assert.That(page, Does.Not.Contain("Secret attic").And.Not.Contain($"placeId={hidden}"));
        }
    }

    [Test]
    public async Task APlaceName_IsEncoded()
    {
        await AddSessionAsync(userA, "<script>x</script>", Today, 30);

        var page = await clientA.GetStringAsync("/Statistics");

        Assert.That(page, Does.Contain("&lt;script&gt;x&lt;/script&gt;").And.Not.Contain("<script>x"));
    }

    [Test]
    public async Task Statistics_FollowSessionsThatAreRecordedEditedAndDeleted()
    {
        var place = await AddPlaceAsync(userA, "Atrium");

        using var created = await PostAsync("/StudySessions/Create", Session(place, "2026-03-18", "60"));
        var afterCreate = TextOf(await ReadAsync("/Statistics"));
        var id = Regex.Match(await clientA.GetStringAsync("/StudySessions"), @"/StudySessions/Edit/(\d+)").Groups[1].Value;

        using var edited = await PostAsync($"/StudySessions/Edit/{id}", Session(place, "2026-03-17", "90"));
        var afterEdit = TextOf(await ReadAsync("/Statistics"));

        using var deleted = await PostAsync($"/StudySessions/Delete/{id}", new Dictionary<string, string>());
        var afterDelete = await ReadAsync("/Statistics");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(edited.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(deleted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(afterCreate, Does.Contain("Total study time 1 h Study sessions 1").And.Contain("Wednesday 1 h"));
            Assert.That(afterEdit, Does.Contain("Total study time 1 h 30 min Study sessions 1").And.Contain("Tuesday 1 h 30 min Wednesday 0 min"));
            Assert.That(afterDelete, Does.Contain("You have not recorded any study sessions yet."));
        }
    }

    private async Task<string> ReadAsync(string url) => WebUtility.HtmlDecode(await clientA.GetStringAsync(url));

    // The text that a reader sees, without the tags and the line breaks between them.
    private static string TextOf(string html)
    {
        var withoutScripts = Regex.Replace(html, "<script.*?</script>", " ", RegexOptions.Singleline);

        return Regex.Replace(Regex.Replace(withoutScripts, "<[^>]*>", " "), @"\s+", " ");
    }

    private static string CurrentPeriod(string page)
        => Regex.Match(page, "<a class=\"btn btn-sm btn-primary\" aria-current=\"page\"[^>]*>([^<]*)</a>").Groups[1].Value;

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
    private async Task<int> AddPlaceAsync(string userId, string name)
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

    private async Task<int> AddSessionAsync(string userId, string placeName, DateOnly date, int minutes)
    {
        var placeId = await AddPlaceAsync(userId, placeName);

        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        context.StudySessions.Add(new StudySession { StudyPlaceId = placeId, OwnerId = userId, Date = date, DurationMinutes = minutes });
        await context.SaveChangesAsync();

        return placeId;
    }
}
