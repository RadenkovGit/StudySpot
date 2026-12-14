using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class PaginationTests
{
    private const string Search = "Tea & study";

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;

    private int sharedPlace;
    private int privatePlaceOfA;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userA = new ApplicationUser { UserName = "anna", Email = "anna@example.test" };
            var userB = new ApplicationUser { UserName = "boris", Email = "boris@example.test" };
            await users.CreateAsync(userA);
            await users.CreateAsync(userB);

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            // Only the places of this test are listed.
            await context.StudyPlaces.ExecuteDeleteAsync();

            // 23 public and 4 private places match the search and type, all of them of user A.
            var shared = Enumerable.Range(1, 23)
                .Select(number => NewPlace($"{Search} {number:00}", userA.Id, isPublic: true))
                .ToList();
            var hidden = Enumerable.Range(1, 4)
                .Select(number => NewPlace($"{Search} hidden {number}", userA.Id, isPublic: false))
                .ToList();
            context.StudyPlaces.AddRange(shared);
            context.StudyPlaces.AddRange(hidden);
            await context.SaveChangesAsync();

            sharedPlace = shared[0].Id;
            privatePlaceOfA = hidden[0].Id;

            // User A has 25 sessions, 12 of them at the first shared place. User B has 3 there.
            for (var day = 0; day < 25; day++)
            {
                var placeId = day < 12 ? sharedPlace : privatePlaceOfA;
                context.StudySessions.Add(NewSession(placeId, userA.Id, day, "of anna"));
            }

            for (var day = 0; day < 3; day++)
            {
                context.StudySessions.Add(NewSession(sharedPlace, userB.Id, day, "of boris"));
            }

            await context.SaveChangesAsync();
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
    public async Task PlaceLinks_KeepTheSearchAndTheType()
    {
        var url = $"/StudyPlaces?search={Uri.EscapeDataString(Search)}&typeId=1";

        var page = await anonymous.GetStringAsync(url);
        var links = PageLinks(page, "/StudyPlaces");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("23 places found."));
            Assert.That(links.Select(q => q["page"]).Distinct(), Is.EquivalentTo(new[] { "2", "3" }));
            Assert.That(links.Select(q => q["search"]), Is.All.EqualTo(Search));
            Assert.That(links.Select(q => q["typeId"]), Is.All.EqualTo("1"));
        }
    }

    [Test]
    public async Task FollowingThePlaceLinks_ShowsEveryAccessiblePlaceOnce()
    {
        var url = $"/StudyPlaces?search={Uri.EscapeDataString(Search)}&typeId=1";
        var forAnonymous = await PlaceIdsOnAllPagesAsync(anonymous, url, pages: 3);
        var forOwner = await PlaceIdsOnAllPagesAsync(clientA, url, pages: 3);
        var forOtherUser = await PlaceIdsOnAllPagesAsync(clientB, url, pages: 3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forAnonymous, Has.Count.EqualTo(23).And.Unique.And.No.Member(privatePlaceOfA));
            Assert.That(forOwner, Has.Count.EqualTo(27).And.Unique.And.Member(privatePlaceOfA));
            Assert.That(forOtherUser, Is.EqualTo(forAnonymous));
        }
    }

    [Test]
    public async Task SearchFormAndClearLink_StartFromTheFirstPageAgain()
    {
        var page = await anonymous.GetStringAsync($"/StudyPlaces?search={Uri.EscapeDataString(Search)}&page=2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Match("<form[^>]*action=\"/StudyPlaces\""));
            Assert.That(page, Does.Not.Contain("name=\"page\""));
            Assert.That(page, Does.Match("href=\"/StudyPlaces\">Clear</a>"));
        }
    }

    [TestCase("", "1")]
    [TestCase("?page=abc", "1")]
    [TestCase("?page=0", "1")]
    [TestCase("?page=-5", "1")]
    [TestCase("?page=99999999999999999999", "1")]
    [TestCase("?page=2", "2")]
    [TestCase("?page=999", "3")]
    [TestCase("?page=2147483647", "3")]
    public async Task AnyPageValue_ShowsAValidPage(string query, string expected)
    {
        using var places = await anonymous.GetAsync("/StudyPlaces" + query);
        using var sessions = await clientA.GetAsync("/StudySessions" + query);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(places.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(ActivePage(await places.Content.ReadAsStringAsync()), Is.EqualTo(expected));
            Assert.That(sessions.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(ActivePage(await sessions.Content.ReadAsStringAsync()), Is.EqualTo(expected));
        }
    }

    [Test]
    public async Task AListThatFitsOnOnePage_HasNoPagination()
    {
        var places = await anonymous.GetStringAsync("/StudyPlaces?search=hidden");
        var sessions = await clientB.GetStringAsync("/StudySessions?page=5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(places, Does.Not.Contain("class=\"pagination"));
            Assert.That(sessions, Does.Not.Contain("class=\"pagination"));
            Assert.That(SessionIds(sessions), Has.Count.EqualTo(3));
        }
    }

    [Test]
    public async Task SessionLinks_KeepThePlace()
    {
        var first = await clientA.GetStringAsync($"/StudySessions?placeId={sharedPlace}");
        var second = await clientA.GetStringAsync($"/StudySessions?placeId={sharedPlace}&page=2");
        var links = PageLinks(first, "/StudySessions");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links, Is.Not.Empty);
            Assert.That(links.Select(q => q["placeId"]), Is.All.EqualTo(sharedPlace.ToString()));
            Assert.That(SessionIds(first), Has.Count.EqualTo(10));
            Assert.That(SessionIds(second), Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task SessionPages_NeverContainAnotherUsersSessions()
    {
        var pages = new List<string>();

        for (var page = 1; page <= 3; page++)
        {
            pages.Add(await clientA.GetStringAsync($"/StudySessions?page={page}"));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pages.SelectMany(SessionIds).ToList(), Has.Count.EqualTo(25).And.Unique);
            Assert.That(pages, Has.None.Contains("of boris"));
        }
    }

    [Test]
    public async Task SessionPages_OfAnotherUsersPrivatePlace_AreNotFound()
    {
        using var other = await clientB.GetAsync($"/StudySessions?placeId={privatePlaceOfA}&page=2");
        using var visitor = await anonymous.GetAsync("/StudySessions?page=2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(other.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(visitor.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(visitor.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
        }
    }

    [Test]
    public async Task HomePage_StillShowsFiveRecentSessions()
    {
        var home = await clientA.GetStringAsync("/");

        Assert.That(Regex.Matches(home, "60 min</td>"), Has.Count.EqualTo(5));
    }

    private static StudyPlace NewPlace(string name, string ownerId, bool isPublic)
        => new() { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ownerId, IsPublic = isPublic };

    private static StudySession NewSession(int placeId, string ownerId, int day, string notes) => new()
    {
        StudyPlaceId = placeId,
        OwnerId = ownerId,
        Date = new DateOnly(2026, 3, 1).AddDays(day),
        DurationMinutes = 60,
        Notes = notes
    };

    // The query parameters of every page link to the given list.
    private static List<Dictionary<string, string>> PageLinks(string html, string path)
        => Regex.Matches(html, "class=\"page-link\"[^>]*href=\"([^\"]+)\"")
            .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
            .Where(href => href.StartsWith(path + "?"))
            .Select(href => QueryHelpers.ParseQuery(href[path.Length..])
                .ToDictionary(pair => pair.Key, pair => pair.Value.ToString()))
            .ToList();

    private static async Task<List<int>> PlaceIdsOnAllPagesAsync(HttpClient client, string url, int pages)
    {
        var ids = new List<int>();
        var next = url;

        // Follows the "Next page" link, as a visitor would.
        for (var page = 1; page <= pages; page++)
        {
            var html = await client.GetStringAsync(next);
            ids.AddRange(Regex.Matches(html, "href=\"/StudyPlaces/Details/(\\d+)\"").Select(m => int.Parse(m.Groups[1].Value)));

            var link = Regex.Match(html, "aria-label=\"Next page\" href=\"([^\"]+)\"");
            Assert.That(link.Success, Is.EqualTo(page < pages), $"Next link on page {page}");
            next = WebUtility.HtmlDecode(link.Groups[1].Value);
        }

        return ids;
    }

    private static List<int> SessionIds(string html)
        => Regex.Matches(html, "href=\"/StudySessions/Delete/(\\d+)\\?").Select(m => int.Parse(m.Groups[1].Value)).ToList();

    private static string ActivePage(string html)
        => Regex.Match(html, "aria-current=\"page\">\\s*<span class=\"page-link\">(\\d+)<").Groups[1].Value;
}
