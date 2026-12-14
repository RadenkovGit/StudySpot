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
public class FavoriteTests
{
    private const int SamplePlace = 1;
    private const string Password = "Favorite-test-1";

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;
    private string userA = null!;
    private string userB = null!;

    private int sharedPlace;
    private int privatePlaceOfA;
    private int privatePlaceOfB;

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
            (userA, userB) = (anna.Id, boris.Id);

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var places = new[]
            {
                NewPlace("Shared hall", anna.Id, isPublic: true),
                NewPlace("Secret of Anna", anna.Id, isPublic: false),
                NewPlace("Secret of Boris", boris.Id, isPublic: false)
            };
            context.StudyPlaces.AddRange(places);
            await context.SaveChangesAsync();
            (sharedPlace, privatePlaceOfA, privatePlaceOfB) = (places[0].Id, places[1].Id, places[2].Id);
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
    public async Task PlacePage_OffersToAddAndThenToRemoveTheFavorite()
    {
        var before = await clientB.GetStringAsync($"/StudyPlaces/Details/{sharedPlace}");

        using var added = await PostAsync(clientB, $"/Favorites/Add/{sharedPlace}");
        var after = await clientB.GetStringAsync(Location(added));

        using var removed = await PostAsync(clientB, $"/Favorites/Remove/{sharedPlace}");
        var last = await clientB.GetStringAsync(Location(removed));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Does.Contain($"action=\"/Favorites/Add/{sharedPlace}\"").And.Contain("Add to favorites"));
            Assert.That(Location(added), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(after, Does.Contain("The place was added to your favorites."));
            Assert.That(after, Does.Contain($"action=\"/Favorites/Remove/{sharedPlace}\"").And.Contain("Remove from favorites"));
            Assert.That(Location(removed), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(last, Does.Contain("The place was removed from your favorites.").And.Contain("Add to favorites"));
        }
    }

    [Test]
    public async Task AnonymousVisitors_HaveNoFavorites()
    {
        var page = await anonymous.GetStringAsync($"/StudyPlaces/Details/{sharedPlace}");

        using var list = await anonymous.GetAsync("/Favorites");
        using var add = await anonymous.PostAsync($"/Favorites/Add/{sharedPlace}", EmptyForm());
        using var remove = await anonymous.PostAsync($"/Favorites/Remove/{sharedPlace}", EmptyForm());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Not.Contain("/Favorites").And.Not.Contain("favorites"));
            Assert.That(new[] { list, add, remove }.Select(r => r.Headers.Location?.AbsolutePath), Is.All.EqualTo("/Account/Login"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task SignedInUsers_HaveALinkToTheirFavorites()
    {
        var home = await clientA.GetStringAsync("/");

        Assert.That(home, Does.Match("<a class=\"nav-link[^>]*href=\"/Favorites\">Favorites</a>"));
    }

    [Test]
    public async Task Add_ForOwnPrivateAndSamplePlaces_ListsThemNewestFirst()
    {
        using var first = await PostAsync(clientA, $"/Favorites/Add/{privatePlaceOfA}");
        using var second = await PostAsync(clientA, $"/Favorites/Add/{SamplePlace}");
        var list = await clientA.GetStringAsync("/Favorites");

        Assert.That(PlaceIds(list), Is.EqualTo(new[] { SamplePlace, privatePlaceOfA }));
    }

    [Test]
    public async Task Add_Twice_KeepsOneFavorite()
    {
        using var first = await PostAsync(clientA, $"/Favorites/Add/{sharedPlace}");
        using var second = await PostAsync(clientA, $"/Favorites/Add/{sharedPlace}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await StoredAsync(), Has.Count.EqualTo(1));
        }
    }

    [TestCase("hidden")]
    [TestCase("9999")]
    [TestCase("-1")]
    [TestCase("abc")]
    [TestCase("")]
    public async Task Add_ForAPlaceTheUserCannotSee_IsNotFound(string id)
    {
        using var response = await PostAsync(clientA, $"/Favorites/Add/{(id == "hidden" ? privatePlaceOfB : id)}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task Favorites_BelongToTheSignedInUserOnly()
    {
        await AddFavoriteAsync(sharedPlace, userA);
        var submitted = new Dictionary<string, string> { ["UserId"] = userA };

        using var removed = await PostAsync(clientB, $"/Favorites/Remove/{sharedPlace}", submitted);
        using var added = await PostAsync(clientB, $"/Favorites/Add/{SamplePlace}", submitted);
        var listOfB = await clientB.GetStringAsync("/Favorites");
        var listOfA = await clientA.GetStringAsync("/Favorites");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaceIds(listOfA), Is.EqualTo(new[] { sharedPlace }));
            Assert.That(PlaceIds(listOfB), Is.EqualTo(new[] { SamplePlace }));
            Assert.That(
                (await StoredAsync()).Select(f => (f.UserId, f.StudyPlaceId)),
                Is.EquivalentTo(new[] { (userA, sharedPlace), (userB, SamplePlace) }));
        }
    }

    [TestCase("Add")]
    [TestCase("Remove")]
    public async Task Changes_WithoutAnAntiforgeryToken_AreRefused(string action)
    {
        await AddFavoriteAsync(SamplePlace, userA);

        var place = action == "Add" ? sharedPlace : SamplePlace;
        using var response = await clientA.PostAsync($"/Favorites/{action}/{place}", EmptyForm());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That((await StoredAsync()).Select(f => f.StudyPlaceId), Is.EqualTo(new[] { SamplePlace }));
        }
    }

    [Test]
    public async Task Changes_AreNotPossibleWithAnAddress()
    {
        await AddFavoriteAsync(SamplePlace, userA);

        using var add = await clientA.GetAsync($"/Favorites/Add/{sharedPlace}");
        using var remove = await clientA.GetAsync($"/Favorites/Remove/{SamplePlace}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(add), Is.EqualTo($"/StudyPlaces/Details/{sharedPlace}"));
            Assert.That(Location(remove), Is.EqualTo($"/StudyPlaces/Details/{SamplePlace}"));
            Assert.That((await StoredAsync()).Select(f => f.StudyPlaceId), Is.EqualTo(new[] { SamplePlace }));
        }
    }

    // The whole way: the refused POST, the sign-in page, its form and the page shown afterwards.
    [TestCase("Add", false, "", "/StudyPlaces/Details/{0}")]
    [TestCase("Remove", true, "", "/StudyPlaces/Details/{0}")]
    [TestCase("Remove", true, "?page=2", "/Favorites?page=2")]
    public async Task ExpiredSignIn_ReturnsToAPageWithoutRepeatingTheChange(
        string action, bool isFavorite, string query, string expected)
    {
        await CreateAccountWithPasswordAsync("clara@example.test");
        if (isFavorite)
        {
            await AddFavoriteAsync(sharedPlace, await IdOfAsync("clara@example.test"));
        }

        var before = (await StoredAsync()).Count;

        using var response = await SubmitAndSignInAsync($"/Favorites/{action}/{sharedPlace}{query}", "clara@example.test");
        using var landing = await anonymous.GetAsync(Location(response));
        using var page = await anonymous.GetAsync(Location(landing));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(response), Is.EqualTo($"/Favorites/{action}/{sharedPlace}{query}"));
            Assert.That(Location(landing), Is.EqualTo(string.Format(expected, sharedPlace)));
            Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await page.Content.ReadAsStringAsync(), Does.Not.Contain("to your favorites.").And.Not.Contain("from your favorites."));
            Assert.That((await StoredAsync()).Count, Is.EqualTo(before));
        }
    }

    [TestCase("Add")]
    [TestCase("Remove")]
    public async Task ExpiredSignIn_ForAPlaceTheUserCannotSee_ReturnsToTheList(string action)
    {
        await CreateAccountWithPasswordAsync("clara@example.test");

        using var response = await SubmitAndSignInAsync($"/Favorites/{action}/{privatePlaceOfB}", "clara@example.test");
        using var landing = await anonymous.GetAsync(Location(response));
        var list = await anonymous.GetStringAsync(Location(landing));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Location(landing), Is.EqualTo("/Favorites"));
            Assert.That(list, Does.Contain("That place is not available").And.Not.Contain("Secret of Boris"));
            Assert.That(await StoredAsync(), Is.Empty);
        }
    }

    [TestCase("hidden")]
    [TestCase("deleted")]
    public async Task Remove_FromThePageOfAPlaceThatIsGone_ShowsTheList(string change)
    {
        await AddFavoriteAsync(sharedPlace, userB);
        await AddFavoriteAsync(SamplePlace, userB);
        var placePage = await clientB.GetStringAsync($"/StudyPlaces/Details/{sharedPlace}");

        using var changed = change == "hidden"
            ? await PostAsync(clientA, $"/StudyPlaces/Edit/{sharedPlace}", HiddenSharedPlace())
            : await PostAsync(clientA, $"/StudyPlaces/Delete/{sharedPlace}");
        using var response = await PostAsync(clientB, $"/Favorites/Remove/{sharedPlace}");
        using var list = await clientB.GetAsync(Location(response));
        var html = await list.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(placePage, Does.Contain($"action=\"/Favorites/Remove/{sharedPlace}\""));
            Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(Location(response), Is.EqualTo("/Favorites"));
            Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(html, Does.Contain("That place is not available").And.Not.Contain("was removed"));
            Assert.That(PlaceIds(html), Is.EqualTo(new[] { SamplePlace }));
        }
    }

    [Test]
    public async Task EmptyList_InvitesToBrowseThePlaces()
    {
        var list = await clientA.GetStringAsync("/Favorites?page=4");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(list, Does.Contain("You have no favorite places yet."));
            Assert.That(list, Does.Not.Contain("class=\"pagination"));
        }
    }

    [Test]
    public async Task List_IsPagedAndRemovingTheLastOneOfAPageShowsThePageBefore()
    {
        var ids = await AddFavoritePlacesAsync(11);
        var first = await clientA.GetStringAsync("/Favorites");
        var second = await clientA.GetStringAsync("/Favorites?page=2");

        using var response = await PostAsync(clientA, $"/Favorites/Remove/{ids[0]}?page=2");
        var afterwards = await clientA.GetStringAsync(Location(response));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaceIds(first), Is.EqualTo(Enumerable.Reverse(ids).Take(10)));
            Assert.That(PlaceIds(second), Is.EqualTo(new[] { ids[0] }));
            Assert.That(first, Does.Contain("href=\"/Favorites?page=2\""));
            Assert.That(second, Does.Contain($"action=\"/Favorites/Remove/{ids[0]}?page=2\""));
            Assert.That(Location(response), Is.EqualTo("/Favorites?page=2"));
            Assert.That(PlaceIds(afterwards), Is.EqualTo(Enumerable.Reverse(ids).Take(10)));
            Assert.That(afterwards, Does.Contain("The place was removed from your favorites."));
            Assert.That(afterwards, Does.Not.Contain("class=\"pagination"));
        }
    }

    // Whatever is sent, the redirect goes to the list or to the place itself.
    [TestCase("?page=https://evil.example", "/Favorites?page=1")]
    [TestCase("?page=-7", "/Favorites?page=1")]
    [TestCase("?returnUrl=https://evil.example", "/StudyPlaces/Details/1")]
    public async Task Remove_CannotRedirectAnywhereElse(string query, string expected)
    {
        using var response = await PostAsync(clientA, $"/Favorites/Remove/{SamplePlace}{query}");

        Assert.That(Location(response), Is.EqualTo(expected));
    }

    [Test]
    public async Task HidingAPlace_TakesItFromTheListOfOthers()
    {
        await AddFavoriteAsync(sharedPlace, userA);
        await AddFavoriteAsync(sharedPlace, userB);

        using var response = await PostAsync(clientA, $"/StudyPlaces/Edit/{sharedPlace}", HiddenSharedPlace());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await clientB.GetStringAsync("/Favorites"), Does.Not.Contain("Shared hall"));
            Assert.That(await clientA.GetStringAsync("/Favorites"), Does.Contain("Shared hall"));
        }
    }

    [Test]
    public async Task DeletingAPlace_TakesItFromEveryList()
    {
        await AddFavoriteAsync(sharedPlace, userA);
        await AddFavoriteAsync(sharedPlace, userB);

        using var response = await PostAsync(clientA, $"/StudyPlaces/Delete/{sharedPlace}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await StoredAsync(), Is.Empty);
            Assert.That(await clientB.GetStringAsync("/Favorites"), Does.Contain("You have no favorite places yet."));
        }
    }

    private static StudyPlace NewPlace(string name, string ownerId, bool isPublic)
        => new() { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ownerId, IsPublic = isPublic };

    private static FormUrlEncodedContent EmptyForm() => new(new Dictionary<string, string>());

    private static Dictionary<string, string> HiddenSharedPlace() => new()
    {
        ["Name"] = "Shared hall",
        ["Location"] = "Main Street 1",
        ["PlaceTypeId"] = "1",
        ["IsPublic"] = "false"
    };

    private async Task CreateAccountWithPasswordAsync(string email)
    {
        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var result = await users.CreateAsync(new ApplicationUser { UserName = email, Email = email }, Password);
        Assert.That(result.Succeeded, Is.True);
    }

    private async Task<string> IdOfAsync(string email)
    {
        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        return (await users.FindByEmailAsync(email))!.Id;
    }

    // Sends the form without being signed in, then signs in on the page that the application offers.
    private async Task<HttpResponseMessage> SubmitAndSignInAsync(string url, string email)
    {
        using var refused = await anonymous.PostAsync(url, EmptyForm());
        var loginPage = await anonymous.GetStringAsync(refused.Headers.Location!.PathAndQuery);
        var action = WebUtility.HtmlDecode(Regex.Match(loginPage, "<form[^>]*action=\"(/Account/Login[^\"]*)\"").Groups[1].Value);
        var token = Regex.Match(loginPage, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await anonymous.PostAsync(action, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = Password,
            ["__RequestVerificationToken"] = token
        }));
    }

    private async Task AddFavoriteAsync(int placeId, string userId, int minute = 0)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        context.Favorites.Add(new Favorite
        {
            UserId = userId,
            StudyPlaceId = placeId,
            CreatedOnUtc = new DateTime(2026, 3, 1, 8, minute, 0, DateTimeKind.Utc)
        });
        await context.SaveChangesAsync();
    }

    // Favorites of user A, returned from the oldest to the newest.
    private async Task<List<int>> AddFavoritePlacesAsync(int count)
    {
        var ids = new List<int>();

        for (var number = 0; number < count; number++)
        {
            using var scope = application.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var place = NewPlace($"Favorite {number}", userA, isPublic: false);
            context.StudyPlaces.Add(place);
            await context.SaveChangesAsync();

            await AddFavoriteAsync(place.Id, userA, number);
            ids.Add(place.Id);
        }

        return ids;
    }

    private async Task<List<Favorite>> StoredAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.Favorites.AsNoTracking().ToListAsync();
    }

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? string.Empty;

    private static List<int> PlaceIds(string html)
        => Regex.Matches(html, "href=\"/StudyPlaces/Details/(\\d+)\"").Select(m => int.Parse(m.Groups[1].Value)).ToList();

    // Takes the token from a form that the signed-in user can always open.
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, Dictionary<string, string>? fields = null)
    {
        var form = await client.GetStringAsync("/StudyPlaces/Create");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent((fields ?? new()).Append(new("__RequestVerificationToken", token))));
    }
}
