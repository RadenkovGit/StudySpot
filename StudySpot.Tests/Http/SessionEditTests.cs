using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class SessionEditTests
{
    private static readonly DateOnly FirstDay = new(2026, 3, 1);
    private static readonly string Today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
    private static readonly string Tomorrow = DateOnly.FromDateTime(DateTime.Today).AddDays(1).ToString("yyyy-MM-dd");

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;
    private string userA = null!;

    private int atrium;
    private int cellar;
    private int privateOfB;
    private int ownerless;

    // The sessions of user A at the atrium from the oldest to the newest, 21 in total.
    private List<int> sessions = null!;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var anna = new ApplicationUser { UserName = "anna", Email = "anna@example.test" };
            var boris = new ApplicationUser { UserName = "boris", Email = "boris@example.test" };
            await users.CreateAsync(anna);
            await users.CreateAsync(boris);
            userA = anna.Id;

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var places = new[]
            {
                NewPlace("Atrium", anna.Id), NewPlace("Cellar", anna.Id), NewPlace("Hideout", boris.Id)
            };
            context.StudyPlaces.AddRange(places);
            await context.SaveChangesAsync();
            (atrium, cellar, privateOfB) = (places[0].Id, places[1].Id, places[2].Id);

            var own = Enumerable.Range(0, 21).Select(day => NewSession(atrium, anna.Id, day)).ToList();
            var legacy = NewSession(atrium, ownerId: null, 0);
            context.StudySessions.AddRange(own);
            context.StudySessions.Add(legacy);
            await context.SaveChangesAsync();
            sessions = own.Select(s => s.Id).ToList();
            ownerless = legacy.Id;
        }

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
    public async Task EditForm_IsFilledWithTheSession()
    {
        var form = await clientA.GetStringAsync($"/StudySessions/Edit/{sessions[3]}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Match($"<option selected=\"selected\" value=\"{atrium}\">Atrium</option>"));
            Assert.That(form, Does.Contain("value=\"2026-03-04\"").And.Contain("value=\"60\""));
            Assert.That(form, Does.Match(">\\s*Notes 3</textarea>"));
            Assert.That(form, Does.Contain("Cellar").And.Not.Contain("Hideout"));
            Assert.That(form, Does.Contain("Save changes").And.Contain("__RequestVerificationToken"));
            Assert.That(form, Does.Contain("data-val-range-min=\"5\"").And.Contain("data-val-length-max=\"200\""));
        }
    }

    [Test]
    public async Task HistoryLinks_CarryThePageAndThePlace()
    {
        var history = await clientA.GetStringAsync($"/StudySessions?placeId={atrium}&page=2");
        var links = Links(history).Where(l => l.Contains("/Edit/") || l.Contains("/Delete/")).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links, Has.Count.EqualTo(20));
            Assert.That(links, Is.All.EndsWith($"?placeId={atrium}&page=2"));
        }
    }

    [TestCase("Edit")]
    [TestCase("Delete")]
    public async Task CancelLink_LeadsBackToTheSamePageAndPlace(string action)
    {
        var page = await clientA.GetStringAsync($"/StudySessions/{action}/{sessions[0]}?placeId={atrium}&page=3");

        Assert.That(Links(page), Has.Member($"/StudySessions?placeId={atrium}&page=3"));
    }

    [Test]
    public async Task Edit_SavesTheChangesAndReturnsToTheSamePage()
    {
        var url = $"/StudySessions/Edit/{sessions[3]}?page=2";

        using var response = await PostAsync(clientA, url, Form(cellar, "2026-05-05", "45", "  Changed  "));

        var stored = await StoredAsync(sessions[3]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo("/StudySessions?page=2"));
            Assert.That(
                (stored.StudyPlaceId, stored.Date, stored.DurationMinutes, stored.Notes, stored.OwnerId),
                Is.EqualTo((cellar, new DateOnly(2026, 5, 5), 45, "Changed", userA)));
        }

        var history = await clientA.GetStringAsync("/StudySessions?page=2");
        Assert.That(history, Does.Contain("The study session was updated."));
    }

    [Test]
    public async Task Edit_ThatMovesTheSessionOutOfTheFilter_ExplainsWhereItWent()
    {
        var url = $"/StudySessions/Edit/{sessions[20]}?placeId={atrium}&page=1";

        using var response = await PostAsync(clientA, url, Form(cellar, "2026-03-21"));
        var history = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudySessions?placeId={atrium}&page=1"));
            Assert.That(history, Does.Contain("It now belongs to another place"));
            Assert.That(SessionIds(history), Has.No.Member(sessions[20]));
        }
    }

    [Test]
    public async Task Edit_UpdatesTheTotalsOfBothPlacesAndTheHomePage()
    {
        using var response = await PostAsync(
            clientA, $"/StudySessions/Edit/{sessions[0]}", Form(cellar, Today, "125"));

        var from = await clientA.GetStringAsync($"/StudyPlaces/Details/{atrium}");
        var to = await clientA.GetStringAsync($"/StudyPlaces/Details/{cellar}");
        var home = await clientA.GetStringAsync("/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(from, Does.Contain("1200 min").Or.Contain("20 h"));
            Assert.That(to, Does.Contain("125 min").Or.Contain("2 h 5 min"));
            var recent = home[home.IndexOf("Recent study sessions", StringComparison.Ordinal)..];
            Assert.That(recent.IndexOf("2 h 5 min</td>", StringComparison.Ordinal), Is.InRange(0, recent.IndexOf("1 h</td>", StringComparison.Ordinal)));
        }
    }

    [TestCase("2000-01-01", "5", 0)]
    [TestCase("2000-01-01", "600", 200)]
    public async Task Edit_AcceptsTheLimits(string date, string duration, int notesLength)
    {
        using var response = await PostAsync(
            clientA, $"/StudySessions/Edit/{sessions[0]}", Form(atrium, date, duration, new string('n', notesLength)));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [TestCase("1999-12-31", "60", 0, "The date cannot be before 2000-01-01.")]
    [TestCase("tomorrow", "60", 0, "The date cannot be in the future.")]
    [TestCase("", "60", 0, "Please enter the date of the session.")]
    [TestCase("2026-03-01", "4", 0, "must be between 5 and 600")]
    [TestCase("2026-03-01", "601", 0, "must be between 5 and 600")]
    [TestCase("2026-03-01", "", 0, "Please enter the duration.")]
    [TestCase("2026-03-01", "60", 201, "maximum length of 200")]
    public async Task Edit_WithAnInvalidValue_ShowsTheFormAgainAndStoresNothing(
        string date, string duration, int notesLength, string message)
    {
        var form = Form(cellar, date == "tomorrow" ? Tomorrow : date, duration, new string('n', notesLength));

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{sessions[0]}?page=3", form);
        var page = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        var stored = await StoredAsync(sessions[0]);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain(message));
            // The submitted place stays selected and the way back is kept.
            Assert.That(page, Does.Contain($"<option selected=\"selected\" value=\"{cellar}\">"));
            Assert.That(page, Does.Contain($"action=\"/StudySessions/Edit/{sessions[0]}?page=3\""));
            Assert.That((stored.StudyPlaceId, stored.DurationMinutes, stored.Notes), Is.EqualTo((atrium, 60, "Notes 0")));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Edit_ToAPlaceThatIsNotAccessible_IsRejected(bool exists)
    {
        var form = Form(exists ? privateOfB : 9999, "2026-03-01");

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{sessions[0]}", form);
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("Please select a valid place.").And.Not.Contain("Hideout"));
            Assert.That((await StoredAsync(sessions[0])).StudyPlaceId, Is.EqualTo(atrium));
        }
    }

    [Test]
    public async Task Edit_IgnoresASubmittedIdAndOwner()
    {
        var form = Form(atrium, "2026-03-01", "70");
        form["Id"] = sessions[1].ToString();
        form["OwnerId"] = "somebody-else";
        form["UserId"] = "somebody-else";

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{sessions[0]}", form);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That((await StoredAsync(sessions[0])).DurationMinutes, Is.EqualTo(70));
            Assert.That((await StoredAsync(sessions[0])).OwnerId, Is.EqualTo(userA));
            Assert.That((await StoredAsync(sessions[1])).DurationMinutes, Is.EqualTo(60));
        }
    }

    [Test]
    public async Task Edit_OfAnotherUsersOwnerlessOrMissingSession_IsNotFound()
    {
        var targets = new[] { (clientB, sessions[0]), (clientA, ownerless), (clientA, 9999) };

        foreach (var (client, id) in targets)
        {
            using var form = await client.GetAsync($"/StudySessions/Edit/{id}");
            using var post = await PostAsync(client, $"/StudySessions/Edit/{id}", Form(atrium, "2026-03-01", "70"));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(form.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), $"GET {id}");
                Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), $"POST {id}");
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That((await StoredAsync(sessions[0])).DurationMinutes, Is.EqualTo(60));
            Assert.That((await StoredAsync(ownerless)).DurationMinutes, Is.EqualTo(60));
        }
    }

    [Test]
    public async Task Edit_WithoutSigningIn_LeadsToTheLoginPage()
    {
        var url = $"/StudySessions/Edit/{sessions[0]}";

        using var form = await anonymous.GetAsync(url);
        using var post = await anonymous.PostAsync(url, new FormUrlEncodedContent(Form(atrium, "2026-03-01", "70")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
            Assert.That(post.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
            Assert.That((await StoredAsync(sessions[0])).DurationMinutes, Is.EqualTo(60));
        }
    }

    [Test]
    public async Task Edit_WithoutAnAntiforgeryToken_IsRefused()
    {
        using var response = await clientA.PostAsync(
            $"/StudySessions/Edit/{sessions[0]}", new FormUrlEncodedContent(Form(atrium, "2026-03-01", "70")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await StoredAsync(sessions[0])).DurationMinutes, Is.EqualTo(60));
        }
    }

    [Test]
    public async Task DeletingTheOnlySessionOfTheLastPage_ReturnsToThePageBefore()
    {
        var oldest = sessions[0];
        var url = $"/StudySessions/Delete/{oldest}?placeId={atrium}&page=3";

        using var response = await PostAsync(clientA, url, new Dictionary<string, string>());
        var history = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudySessions?placeId={atrium}&page=3"));
            Assert.That(history, Does.Contain("The study session was deleted."));
            Assert.That(history, Does.Match("aria-current=\"page\">\\s*<span class=\"page-link\">2<"));
            Assert.That(SessionIds(history), Is.EqualTo(Enumerable.Reverse(sessions).Skip(10).Take(10)));
        }
    }

    // Whatever is sent, the redirect goes to the history, with numbers only.
    [TestCase("?page=https://evil.example&placeId=//evil.example", "/StudySessions?page=1")]
    [TestCase("?page=-7&returnUrl=https://evil.example", "/StudySessions?page=1")]
    public async Task ReturnValues_CannotLeadAnywhereElse(string query, string expected)
    {
        using var edit = await PostAsync(clientA, $"/StudySessions/Edit/{sessions[0]}{query}", Form(atrium, "2026-03-01"));
        using var delete = await PostAsync(clientA, $"/StudySessions/Delete/{sessions[0]}{query}", new Dictionary<string, string>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(edit), Is.EqualTo(expected));
            Assert.That(Location(delete), Is.EqualTo(expected));
        }
    }

    private static StudyPlace NewPlace(string name, string ownerId)
        => new() { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ownerId };

    private static StudySession NewSession(int placeId, string? ownerId, int day) => new()
    {
        StudyPlaceId = placeId,
        OwnerId = ownerId,
        Date = FirstDay.AddDays(day),
        DurationMinutes = 60,
        Notes = $"Notes {day}"
    };

    private static Dictionary<string, string> Form(int placeId, string date, string duration = "60", string notes = "") => new()
    {
        ["StudyPlaceId"] = placeId.ToString(),
        ["Date"] = date,
        ["DurationMinutes"] = duration,
        ["Notes"] = notes
    };

    private async Task<StudySession> StoredAsync(int id)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.StudySessions.AsNoTracking().SingleAsync(s => s.Id == id);
    }

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    private static List<string> Links(string html)
        => Regex.Matches(html, "href=\"([^\"]+)\"").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();

    private static List<int> SessionIds(string html)
        => Regex.Matches(html, "href=\"/StudySessions/Edit/(\\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();

    // Takes the token from a form that the signed-in user can always open.
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, Dictionary<string, string> fields)
    {
        var form = await client.GetStringAsync("/StudySessions/Create");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }
}
