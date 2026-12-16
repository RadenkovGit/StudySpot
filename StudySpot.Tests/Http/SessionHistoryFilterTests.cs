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
public class SessionHistoryFilterTests
{
    private static readonly DateOnly FirstDay = new(2026, 3, 1);
    private static readonly string Today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd");
    private static readonly string Tomorrow = DateOnly.FromDateTime(DateTime.Today).AddDays(1).ToString("yyyy-MM-dd");

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;
    private HttpClient clientC = null!;

    private int atrium;
    private int cellar;
    private int hideout;
    private int commons;

    // 25 sessions of 60 minutes at the atrium on 1-25 March, from the oldest to the newest.
    private List<int> atriumSessions = null!;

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
            await users.CreateAsync(new ApplicationUser { UserName = "clara", Email = "clara@example.test" });

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var places = new[]
            {
                NewPlace("Atrium", anna.Id, false), NewPlace("Cellar", anna.Id, false),
                NewPlace("Hideout", boris.Id, false), NewPlace("Commons", boris.Id, true)
            };
            context.StudyPlaces.AddRange(places);
            await context.SaveChangesAsync();
            (atrium, cellar, hideout, commons) = (places[0].Id, places[1].Id, places[2].Id, places[3].Id);

            var own = Enumerable.Range(0, 25).Select(day => NewSession(atrium, anna.Id, FirstDay.AddDays(day), 60)).ToList();
            context.StudySessions.AddRange(own);
            context.StudySessions.AddRange(
                NewSession(cellar, anna.Id, new DateOnly(2026, 4, 1), 30),
                NewSession(cellar, anna.Id, new DateOnly(2026, 4, 2), 90),
                NewSession(commons, anna.Id, new DateOnly(2026, 4, 2), 45),
                NewSession(hideout, boris.Id, new DateOnly(2026, 3, 10), 500),
                NewSession(atrium, null, new DateOnly(2026, 3, 10), 400));
            await context.SaveChangesAsync();
            atriumSessions = own.Select(s => s.Id).ToList();
        }

        anonymous = application.CreateAnonymousClient();
        clientA = await application.CreateClientForAsync("anna");
        clientB = await application.CreateClientForAsync("boris");
        clientC = await application.CreateClientForAsync("clara");
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        clientA.Dispose();
        clientB.Dispose();
        clientC.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task History_ShowsTheSummaryOfAllSessionsOnEveryPage()
    {
        var first = await clientA.GetStringAsync("/StudySessions");
        var last = await clientA.GetStringAsync("/StudySessions?page=3");

        using (Assert.EnterMultipleScope())
        {
            // 25 at the atrium (25 h), 2 at the cellar (2 h) and 1 at the commons (45 min).
            Assert.That(Summary(first), Is.EqualTo("28 sessions - 27 h 45 min"));
            Assert.That(Summary(last), Is.EqualTo("28 sessions - 27 h 45 min"));
            Assert.That(SessionIds(first), Has.Count.EqualTo(10));
            Assert.That(SessionIds(last), Has.Count.EqualTo(8));
        }
    }

    [Test]
    public async Task Dates_AreInclusiveAndEitherOneCanBeLeftOut()
    {
        var range = await clientA.GetStringAsync("/StudySessions?from=2026-03-10&to=2026-03-12");
        var fromOnly = await clientA.GetStringAsync("/StudySessions?from=2026-03-25");
        var toOnly = await clientA.GetStringAsync("/StudySessions?to=2026-03-01");
        var oneDay = await clientA.GetStringAsync("/StudySessions?from=2026-04-02&to=2026-04-02");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SessionIds(range), Is.EqualTo(new[] { atriumSessions[11], atriumSessions[10], atriumSessions[9] }));
            Assert.That(Summary(range), Is.EqualTo("3 sessions - 3 h"));
            // 25 March, then the three of April.
            Assert.That(Summary(fromOnly), Is.EqualTo("4 sessions - 3 h 45 min"));
            Assert.That(SessionIds(toOnly), Is.EqualTo(new[] { atriumSessions[0] }));
            Assert.That(Summary(oneDay), Is.EqualTo("2 sessions - 2 h 15 min"));
        }
    }

    [Test]
    public async Task PlaceDatesAndSort_AreCombined()
    {
        var history = await clientA.GetStringAsync($"/StudySessions?placeId={cellar}&from=2026-04-01&to=2026-04-30&sort=LongestDuration");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Summary(history), Is.EqualTo("2 sessions - 2 h"));
            Assert.That(Regex.Matches(history, "(\\d+) min</td>").Select(m => m.Groups[1].Value), Is.EqualTo(new[] { "90", "30" }));
            Assert.That(history, Does.Contain("<option value=\"LongestDuration\" selected=\"selected\">"));
            Assert.That(history, Does.Contain($"<option selected=\"selected\" value=\"{cellar}\">Cellar</option>"));
        }
    }

    [TestCase("OldestFirst", "2026-03-01")]
    [TestCase("NewestFirst", "2026-04-02")]
    public async Task Sort_OrdersByDate(string sort, string firstDate)
    {
        var history = await clientA.GetStringAsync($"/StudySessions?sort={sort}");

        Assert.That(Regex.Match(history, "<span class=\"text-nowrap\">([\\d-]+)</span>").Groups[1].Value, Is.EqualTo(firstDate));
    }

    [Test]
    public async Task Sort_ByDurationOrdersTheWholeHistory()
    {
        var longest = await clientA.GetStringAsync("/StudySessions?sort=LongestDuration");
        var shortest = await clientA.GetStringAsync("/StudySessions?sort=ShortestDuration");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Durations(longest).First(), Is.EqualTo(90));
            Assert.That(Durations(shortest).First(), Is.EqualTo(30));
        }
    }

    [TestCase("")]
    [TestCase("?sort=sideways")]
    [TestCase("?sort=99")]
    [TestCase("?sort=")]
    [TestCase("?sort=1")]
    [TestCase("?sort=oldestfirst")]
    [TestCase("?sort=NewestFirst,OldestFirst")]
    [TestCase("?sort=OldestFirst,LongestDuration")]
    [TestCase("?sort=OldestFirst&sort=LongestDuration")]
    [TestCase("?sort=OldestFirst&sort=OldestFirst")]
    public async Task InvalidSort_FallsBackToTheDefault(string query)
    {
        using var response = await clientA.GetAsync($"/StudySessions{query}");
        var history = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(history, Does.Contain("<option value=\"NewestFirst\" selected=\"selected\">"));
            Assert.That(Summary(history), Is.EqualTo("28 sessions - 27 h 45 min"));
            // The newest session comes first and the links to the other pages carry no sort.
            Assert.That(Regex.Match(history, "<span class=\"text-nowrap\">([\\d-]+)</span>").Groups[1].Value, Is.EqualTo("2026-04-02"));
            Assert.That(Links(history).Where(l => l.StartsWith("/StudySessions?")), Is.All.Not.Contain("sort="));
        }
    }

    [Test]
    public async Task PlaceDropdown_HoldsOnlyThePlacesTheUserCanSee()
    {
        var history = await clientA.GetStringAsync("/StudySessions");
        var options = Regex.Matches(history, "<option[^>]*value=\"(\\d*)\"[^>]*>([^<]+)</option>")
            .Where(m => m.Groups[1].Value == string.Empty || int.TryParse(m.Groups[1].Value, out _))
            .Select(m => m.Groups[2].Value)
            .ToList();

        Assert.That(options, Is.SupersetOf(new[] { "All places", "Atrium", "Cellar", "Commons" }));
        Assert.That(history, Does.Not.Contain("Hideout"));
    }

    [Test]
    public async Task PlaceLinks_FromThePlaceDetailsStillWork()
    {
        var details = await clientA.GetStringAsync($"/StudyPlaces/Details/{atrium}");
        var history = await clientA.GetStringAsync($"/StudySessions?placeId={atrium}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(details, Does.Contain($"href=\"/StudySessions?placeId={atrium}\""));
            Assert.That(Summary(history), Is.EqualTo("25 sessions - 25 h"));
            Assert.That(history, Does.Contain("Showing sessions for"));
        }
    }

    [TestCase("?placeId=abc")]
    [TestCase("?placeId=999999")]
    [TestCase("?placeId=-1")]
    public async Task UnknownOrMalformedPlace_IsNotFound(string query)
    {
        using var response = await clientA.GetAsync($"/StudySessions{query}&from=2026-03-01");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task PlaceOfAnotherUser_IsNotFoundAndNeverListed()
    {
        using var private404 = await clientA.GetAsync($"/StudySessions?placeId={hideout}");
        var own = await clientB.GetStringAsync("/StudySessions");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(private404.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(Summary(own), Is.EqualTo("1 session - 8 h 20 min"));
            Assert.That(own, Does.Not.Contain("Atrium"));
        }
    }

    [Test]
    public async Task Anonymous_IsSentToTheSignInPage()
    {
        using var response = await anonymous.GetAsync("/StudySessions?from=2026-03-01");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [TestCase("from=abc", "The From date is not a valid date.")]
    [TestCase("to=31%2F31%2F2026", "The To date is not a valid date.")]
    [TestCase("from=2026-02-30", "The From date is not a valid date.")]
    [TestCase("from=1999-12-31", "The From date cannot be before 2000-01-01.")]
    [TestCase("to=1999-01-01", "The To date cannot be before 2000-01-01.")]
    [TestCase("from=2026-03-10&to=2026-03-09", "The To date cannot be earlier than the From date.")]
    public async Task InvalidDates_AreExplainedWithoutAnError(string query, string message)
    {
        using var response = await clientA.GetAsync($"/StudySessions?{query}");
        var history = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(history, Does.Contain(message));
            Assert.That(history, Does.Contain("Choose valid dates to see the sessions."));
            Assert.That(history, Does.Not.Contain("<table").And.Not.Contain("studied"));
        }
    }

    [Test]
    public async Task FutureDates_AreRejected()
    {
        var from = await clientA.GetStringAsync($"/StudySessions?from={Tomorrow}");
        var to = await clientA.GetStringAsync($"/StudySessions?to={Tomorrow}");
        var today = await clientA.GetStringAsync($"/StudySessions?from=2026-04-02&to={Today}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(from, Does.Contain("The From date cannot be in the future."));
            Assert.That(to, Does.Contain("The To date cannot be in the future."));
            Assert.That(today, Does.Not.Contain("cannot be in the future"));
            Assert.That(Summary(today), Is.EqualTo("2 sessions - 2 h 15 min"));
        }
    }

    [Test]
    public async Task DateInputs_CarryTheLimitsOfTheSessionForm()
    {
        var history = await clientA.GetStringAsync("/StudySessions?from=2026-03-10&to=2026-03-12");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history, Does.Contain($"min=\"2000-01-01\" max=\"{Today}\" value=\"2026-03-10\""));
            Assert.That(history, Does.Contain($"min=\"2000-01-01\" max=\"{Today}\" value=\"2026-03-12\""));
        }
    }

    [Test]
    public async Task FiltersWithoutMatches_ShowAHelpfulMessage()
    {
        var history = await clientA.GetStringAsync("/StudySessions?from=2026-06-01&to=2026-06-30");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history, Does.Contain("No sessions match the selected filters."));
            Assert.That(history, Does.Contain("name=\"from\""));
            Assert.That(history, Does.Not.Contain("studied").And.Not.Contain("<table"));
        }
    }

    [Test]
    public async Task UserWithoutSessions_SeesTheEmptyHistory()
    {
        var plain = await clientC.GetStringAsync("/StudySessions");
        var filtered = await clientC.GetStringAsync("/StudySessions?from=2026-03-01");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plain, Does.Contain("You have not recorded any study sessions yet."));
            Assert.That(plain, Does.Not.Contain("name=\"from\""));
            Assert.That(filtered, Does.Contain("You have not recorded any study sessions yet."));
        }
    }

    [Test]
    public async Task Pagination_KeepsEveryFilterAndTheSort()
    {
        var history = await clientA.GetStringAsync($"/StudySessions?placeId={atrium}&from=2026-03-01&to=2026-03-31&sort=OldestFirst");
        var next = Links(history).Where(l => l.StartsWith("/StudySessions")).Where(l => l.Contains("page=")).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(next, Is.Not.Empty);
            Assert.That(next, Is.All.Contain($"placeId={atrium}").And.Contain("from=2026-03-01").And.Contain("to=2026-03-31").And.Contain("sort=OldestFirst"));
            Assert.That(Summary(history), Is.EqualTo("25 sessions - 25 h"));
        }

        var second = await clientA.GetStringAsync($"/StudySessions?placeId={atrium}&from=2026-03-01&to=2026-03-31&sort=OldestFirst&page=2");
        Assert.That(SessionIds(second), Is.EqualTo(atriumSessions.Skip(10).Take(10)));
    }

    [Test]
    public async Task Pagination_DoesNotAddTheDefaults()
    {
        var history = await clientA.GetStringAsync("/StudySessions?sort=NewestFirst");
        var pages = Links(history).Where(l => l.Contains("page=")).ToList();

        Assert.That(pages, Is.Not.Empty.And.All.Not.Contain("sort="));
    }

    [Test]
    public async Task HistoryLinks_CarryTheFiltersTheSortAndThePage()
    {
        var url = $"/StudySessions?placeId={atrium}&from=2026-03-01&to=2026-03-31&sort=OldestFirst&page=2";
        var history = await clientA.GetStringAsync(url);
        var links = Links(history).Where(l => l.Contains("/Edit/") || l.Contains("/Delete/")).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links, Has.Count.EqualTo(20));
            Assert.That(links, Is.All.EndsWith($"?placeId={atrium}&from=2026-03-01&to=2026-03-31&sort=OldestFirst&page=2"));
        }
    }

    [TestCase("Edit")]
    [TestCase("Delete")]
    public async Task EditAndDeletePages_KeepThePositionForTheFormAndTheBackLink(string action)
    {
        var query = $"?placeId={atrium}&from=2026-03-01&to=2026-03-31&sort=ShortestDuration&page=2";
        var page = await clientA.GetStringAsync($"/StudySessions/{action}/{atriumSessions[0]}{query}");
        var links = Links(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Actions(page), Has.Member($"/StudySessions/{action}/{atriumSessions[0]}{query}"));
            Assert.That(links, Has.Member($"/StudySessions{query}"));
        }
    }

    [Test]
    public async Task EditFailingValidation_KeepsThePosition()
    {
        var query = "?from=2026-03-01&to=2026-03-31&sort=OldestFirst&page=2";

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[0]}{query}", Form(atrium, Tomorrow));
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("The date cannot be in the future."));
            Assert.That(Actions(page), Has.Member($"/StudySessions/Edit/{atriumSessions[0]}{query}"));
            Assert.That(Links(page), Has.Member($"/StudySessions{query}"));
        }
    }

    [Test]
    public async Task SavingAnEdit_ReturnsToTheSameFilteredPage()
    {
        var query = $"?placeId={atrium}&from=2026-03-01&to=2026-03-31&sort=LongestDuration&page=2";

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[3]}{query}", Form(atrium, "2026-03-04", "75"));
        var history = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudySessions{query}"));
            Assert.That(history, Does.Contain("The study session was updated."));
            Assert.That(history, Does.Not.Contain("no longer shows it"));
            Assert.That(Summary(history), Is.EqualTo("25 sessions - 25 h 15 min"));
        }
    }

    [TestCase("2026-04-20", "Its date is outside the selected dates, so this list no longer shows it.")]
    [TestCase("2026-02-01", "Its date is outside the selected dates, so this list no longer shows it.")]
    public async Task SessionMovedOutsideTheDates_ExplainsWhyItDisappeared(string date, string reason)
    {
        var query = "?from=2026-03-01&to=2026-03-31";

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[0]}{query}", Form(atrium, date));
        var history = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudySessions{query}&page=1"));
            Assert.That(history, Does.Contain(reason));
            Assert.That(SessionIds(history), Does.Not.Contain(atriumSessions[0]));
        }
    }

    [Test]
    public async Task SessionMovedToAnotherPlace_ExplainsWhyItDisappeared()
    {
        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[0]}?placeId={atrium}", Form(cellar, "2026-03-01"));
        var history = await clientA.GetStringAsync(Location(response));

        Assert.That(history, Does.Contain("It now belongs to another place, so this list no longer shows it."));
    }

    [Test]
    public async Task SessionMovedOutOfThePlaceAndTheDates_NamesBothReasons()
    {
        var query = $"?placeId={atrium}&from=2026-03-01&to=2026-03-31";

        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[0]}{query}", Form(cellar, "2026-04-20"));
        var history = await clientA.GetStringAsync(Location(response));

        Assert.That(history, Does.Contain("It now belongs to another place and its date is outside the selected dates, so this list no longer shows it."));
    }

    [Test]
    public async Task SessionStillInsideTheFilters_DoesNotMentionAMove()
    {
        using var response = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[0]}?from=2026-03-01&to=2026-03-31", Form(atrium, "2026-03-31"));
        var history = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(history, Does.Contain("The study session was updated."));
            Assert.That(history, Does.Not.Contain("no longer shows it"));
        }
    }

    [Test]
    public async Task Deleting_ReturnsToTheFilteredHistoryAndUpdatesTheTotals()
    {
        var query = "?from=2026-03-01&to=2026-03-31&sort=OldestFirst&page=1";

        using var response = await PostAsync(clientA, $"/StudySessions/Delete/{atriumSessions[0]}{query}", new Dictionary<string, string>());
        var history = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/StudySessions{query}"));
            Assert.That(history, Does.Contain("The study session was deleted."));
            Assert.That(Summary(history), Is.EqualTo("24 sessions - 24 h"));
        }
    }

    // Whatever is sent, the redirect goes to the history and only the understood values are carried.
    [TestCase("?from=https://evil.example&to=//evil.example&sort=https://evil.example&page=2", "/StudySessions?page=2")]
    [TestCase("?from=2026-03-01%0d%0aLocation:%20https://evil.example&sort=OldestFirst", "/StudySessions?sort=OldestFirst&page=1")]
    [TestCase("?from=2026-03-02&to=2026-03-03&returnUrl=https://evil.example", "/StudySessions?from=2026-03-02&to=2026-03-03&page=1")]
    public async Task ReturnValues_CannotLeadAnywhereElse(string query, string expected)
    {
        using var edit = await PostAsync(clientA, $"/StudySessions/Edit/{atriumSessions[0]}{query}", Form(atrium, "2026-03-02"));
        using var delete = await PostAsync(clientA, $"/StudySessions/Delete/{atriumSessions[1]}{query}", new Dictionary<string, string>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(edit), Is.EqualTo(expected));
            Assert.That(Location(delete), Is.EqualTo(expected));
        }
    }

    [TestCase("sort=2")]
    [TestCase("sort=OldestFirst,LongestDuration")]
    [TestCase("sort=OldestFirst&sort=LongestDuration")]
    [TestCase("sort=OldestFirst&sort=OldestFirst")]
    public async Task InvalidSort_IsNotCarriedThroughEditAndDelete(string sort)
    {
        var editUrl = $"/StudySessions/Edit/{atriumSessions[0]}?{sort}&page=2";
        var deleteUrl = $"/StudySessions/Delete/{atriumSessions[0]}?{sort}&page=2";

        var editPage = await clientA.GetStringAsync(editUrl);
        var deletePage = await clientA.GetStringAsync(deleteUrl);
        using var edit = await PostAsync(clientA, editUrl, Form(atrium, "2026-03-01"));
        using var delete = await PostAsync(clientA, deleteUrl, new Dictionary<string, string>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Links(editPage).Concat(Actions(editPage)), Is.All.Not.Contain("sort="));
            Assert.That(Links(deletePage).Concat(Actions(deletePage)), Is.All.Not.Contain("sort="));
            Assert.That(Location(edit), Is.EqualTo("/StudySessions?page=2"));
            Assert.That(Location(delete), Is.EqualTo("/StudySessions?page=2"));
        }
    }

    [Test]
    public async Task EditingASessionOfAnotherUser_IsStillNotFound()
    {
        using var response = await clientB.GetAsync($"/StudySessions/Edit/{atriumSessions[0]}?from=2026-03-01");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static StudyPlace NewPlace(string name, string ownerId, bool isPublic)
        => new() { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ownerId, IsPublic = isPublic };

    private static StudySession NewSession(int placeId, string? ownerId, DateOnly date, int minutes)
        => new() { StudyPlaceId = placeId, OwnerId = ownerId, Date = date, DurationMinutes = minutes };

    private static Dictionary<string, string> Form(int placeId, string date, string duration = "60") => new()
    {
        ["StudyPlaceId"] = placeId.ToString(),
        ["Date"] = date,
        ["DurationMinutes"] = duration,
        ["Notes"] = string.Empty
    };

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    private static List<string> Links(string html)
        => Regex.Matches(html, "href=\"([^\"]+)\"").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();

    private static List<string> Actions(string html)
        => Regex.Matches(html, "action=\"([^\"]+)\"").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();

    private static List<int> SessionIds(string html)
        => Regex.Matches(html, "href=\"/StudySessions/Edit/(\\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();

    private static List<int> Durations(string html)
        => Regex.Matches(html, "(\\d+) min</td>").Select(m => int.Parse(m.Groups[1].Value)).ToList();

    // "28 sessions - 27 h 45 min", or an empty text when the summary is not shown.
    private static string Summary(string html)
    {
        var match = Regex.Match(html, "<strong>(\\d+)</strong> (sessions?) &middot;\\s*<strong>([^<]+)</strong> studied");

        return match.Success ? $"{match.Groups[1].Value} {match.Groups[2].Value} - {match.Groups[3].Value}" : string.Empty;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, Dictionary<string, string> fields)
    {
        var form = await client.GetStringAsync("/StudySessions/Create");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }
}
