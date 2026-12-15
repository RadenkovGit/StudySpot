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
public class PlaceFilterTests
{
    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;

    private readonly Dictionary<string, int> ids = new();

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userA = new ApplicationUser { UserName = "anna", Email = "anna@example.test" };
            var userB = new ApplicationUser { UserName = "boris", Email = "boris@example.test" };
            var reviewer1 = new ApplicationUser { UserName = "reviewer1", Email = "r1@example.test" };
            var reviewer2 = new ApplicationUser { UserName = "reviewer2", Email = "r2@example.test" };
            foreach (var user in new[] { userA, userB, reviewer1, reviewer2 })
            {
                await users.CreateAsync(user);
            }

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            await context.StudyPlaces.ExecuteDeleteAsync();

            var places = new[]
            {
                NewPlace("Alpha", userA.Id, isPublic: true, wifi: true, outlets: true),
                NewPlace("Bravo", userB.Id, isPublic: true, wifi: true, outlets: false),
                NewPlace("Charlie", null, isPublic: true, wifi: false, outlets: false),
                NewPlace("Delta secret", userB.Id, isPublic: false, wifi: true, outlets: false),
                NewPlace("Echo mine", userA.Id, isPublic: false, wifi: true, outlets: true)
            };
            context.StudyPlaces.AddRange(places);
            // Twelve more public places of anna with Wi-Fi, so that a filtered list needs a second page.
            var fillers = Enumerable.Range(1, 12)
                .Select(number => NewPlace($"Filler {number:00}", userA.Id, isPublic: true, wifi: true, outlets: false))
                .ToList();
            context.StudyPlaces.AddRange(fillers);
            await context.SaveChangesAsync();

            foreach (var place in places.Concat(fillers))
            {
                ids[place.Name] = place.Id;
            }

            context.Reviews.AddRange(
                NewReview(ids["Alpha"], reviewer1.Id, 5),
                NewReview(ids["Alpha"], reviewer2.Id, 5),
                NewReview(ids["Bravo"], reviewer1.Id, 4));
            context.Favorites.AddRange(
                new Favorite { UserId = userB.Id, StudyPlaceId = ids["Alpha"], CreatedOnUtc = DateTime.UtcNow },
                new Favorite { UserId = userA.Id, StudyPlaceId = ids["Bravo"], CreatedOnUtc = DateTime.UtcNow });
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
    public async Task WithoutQuery_TheListShowsEveryVisiblePlace_AndTheNewControls()
    {
        var page = await clientA.GetStringAsync("/StudyPlaces");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("16 places found."));
            Assert.That(page, Does.Contain("Sort by").And.Contain("Minimum rating"));
            Assert.That(page, Does.Contain("name=\"wifi\"").And.Contain("name=\"outlets\""));
            Assert.That(page, Does.Contain("name=\"mine\"").And.Contain("name=\"favorites\""));
            Assert.That(page, Does.Not.Contain("checked=\"checked\""));
        }
    }

    [Test]
    public async Task ForAnAnonymousVisitor_MyPlacesAndFavoritesAreNotOffered()
    {
        var page = await anonymous.GetStringAsync("/StudyPlaces");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("15 places found."));
            Assert.That(page, Does.Contain("name=\"wifi\""));
            Assert.That(page, Does.Not.Contain("name=\"mine\"").And.Not.Contain("name=\"favorites\""));
        }
    }

    [Test]
    public async Task AnonymousVisitor_CannotReachPrivatePlacesOrFavoritesThroughTheQuery()
    {
        var page = await anonymous.GetStringAsync("/StudyPlaces?mine=true&favorites=true&wifi=true&sort=HighestRated");
        var listed = PlaceNames(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listed, Does.Not.Contain("Delta secret").And.Not.Contain("Echo mine"));
            Assert.That(listed, Does.Contain("Alpha").And.Contain("Bravo"));
            Assert.That(page, Does.Contain("14 places found."));
            Assert.That(page, Does.Not.Contain("mine=").And.Not.Contain("favorites="));
        }
    }

    [Test]
    public async Task Favorites_AreSeparateForEveryUser()
    {
        var forA = PlaceNames(await clientA.GetStringAsync("/StudyPlaces?favorites=true"));
        var forB = PlaceNames(await clientB.GetStringAsync("/StudyPlaces?favorites=true"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forA, Is.EqualTo(new[] { "Bravo" }));
            Assert.That(forB, Is.EqualTo(new[] { "Alpha" }));
        }
    }

    [Test]
    public async Task MyPlaces_ShowsOnlyThePlacesOfTheSignedInUser()
    {
        var forB = PlaceNames(await clientB.GetStringAsync("/StudyPlaces?mine=true"));
        var forA = PlaceNames(await clientA.GetStringAsync("/StudyPlaces?mine=true"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forB, Is.EqualTo(new[] { "Bravo", "Delta secret" }));
            Assert.That(forA.Take(2), Is.EqualTo(new[] { "Alpha", "Echo mine" }));
            Assert.That(forA, Does.Not.Contain("Bravo").And.Not.Contain("Charlie"));
        }
    }

    [Test]
    public async Task MinRatingAndSort_ShowTheRatedPlacesBestFirst()
    {
        var page = await anonymous.GetStringAsync("/StudyPlaces?minRating=4&sort=HighestRated");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(PlaceNames(page), Is.EqualTo(new[] { "Alpha", "Bravo" }));
            Assert.That(page, Does.Contain("2 places found."));
            Assert.That(page, Does.Contain("5.0 / 5 (2)"));
        }
    }

    [Test]
    public async Task HighestRated_ListsUnratedPlacesAfterTheRatedOnes()
    {
        var names = PlaceNames(await anonymous.GetStringAsync("/StudyPlaces?sort=HighestRated"));

        Assert.That(names.Take(3), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie" }));
    }

    [Test]
    public async Task MostReviewed_ListsThePlaceWithMostReviewsFirst()
    {
        var names = PlaceNames(await anonymous.GetStringAsync("/StudyPlaces?sort=MostReviewed"));

        Assert.That(names.Take(3), Is.EqualTo(new[] { "Alpha", "Bravo", "Charlie" }));
    }

    [Test]
    public async Task NameDescending_ReversesTheNameOrder()
    {
        var names = PlaceNames(await anonymous.GetStringAsync("/StudyPlaces?sort=NameDescending"));

        Assert.That(names.Take(2), Is.EqualTo(new[] { "Filler 12", "Filler 11" }));
    }

    [TestCase("wifi=maybe")]
    [TestCase("outlets=2")]
    [TestCase("mine=x")]
    [TestCase("favorites=%00")]
    [TestCase("minRating=abc")]
    [TestCase("minRating=2")]
    [TestCase("minRating=4.4999")]
    [TestCase("minRating=NaN")]
    [TestCase("minRating=1e999")]
    [TestCase("sort=bogus")]
    [TestCase("sort=42")]
    [TestCase("sort=-1")]
    [TestCase("sort=")]
    [TestCase("page=zzz&wifi=&mine=")]
    public async Task InvalidParameters_AreIgnored_AndTheDefaultListIsShown(string query)
    {
        using var response = await clientA.GetAsync($"/StudyPlaces?{query}");
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("16 places found."));
            Assert.That(page, Does.Not.Contain("checked=\"checked\""));
        }
    }

    [TestCase("typeId=abc")]
    [TestCase("typeId=999")]
    public async Task AnInvalidTypeId_IsStillNotFound(string query)
    {
        using var response = await clientA.GetAsync($"/StudyPlaces?{query}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task TheFormKeepsEverySelectedValue()
    {
        var page = await clientA.GetStringAsync(
            "/StudyPlaces?search=al&typeId=1&wifi=true&outlets=true&minRating=4.5&mine=true&favorites=true&sort=HighestRated");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("id=\"search\" name=\"search\" value=\"al\""));
            Assert.That(page, Does.Contain("<option selected=\"selected\" value=\"1\">"));
            Assert.That(page, Does.Contain("<option value=\"4.5\" selected=\"selected\">"));
            Assert.That(page, Does.Contain("<option value=\"HighestRated\" selected=\"selected\">"));
            foreach (var name in new[] { "wifi", "outlets", "mine", "favorites" })
            {
                Assert.That(page, Does.Contain($"id=\"{name}\" name=\"{name}\" value=\"true\" checked=\"checked\""), name);
            }
        }
    }

    [Test]
    public async Task TheFilterPanelIsOpenOnSmallScreens_OnlyWhenAFilterIsActive()
    {
        var closed = await clientA.GetStringAsync("/StudyPlaces?search=al&sort=NameDescending");
        var open = await clientA.GetStringAsync("/StudyPlaces?minRating=3");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(closed, Does.Contain("id=\"moreFilters\" class=\"col-12 collapse d-md-block\"").And.Contain("aria-expanded=\"false\""));
            Assert.That(open, Does.Contain("id=\"moreFilters\" class=\"col-12 collapse d-md-block show\"").And.Contain("aria-expanded=\"true\""));
        }
    }

    [Test]
    public async Task PageLinks_KeepEveryFilterAndTheOrder_ButNotTheDefaults()
    {
        var page = await clientA.GetStringAsync("/StudyPlaces?wifi=true&mine=true&sort=NameDescending&search=%20%20&minRating=zzz");
        var links = PageLinks(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("14 places found."));
            Assert.That(links, Is.Not.Empty);
            Assert.That(links.Select(q => q["page"]).Distinct(), Is.EquivalentTo(new[] { "2" }));
            Assert.That(links.Select(q => q["wifi"]), Is.All.EqualTo("true"));
            Assert.That(links.Select(q => q["mine"]), Is.All.EqualTo("true"));
            Assert.That(links.Select(q => q["sort"]), Is.All.EqualTo("NameDescending"));
            Assert.That(links.SelectMany(q => q.Keys).Distinct(), Is.EquivalentTo(new[] { "page", "wifi", "mine", "sort" }));
        }
    }

    [Test]
    public async Task PageLinks_KeepTheRatingTypeAndSearch()
    {
        // Twelve more places with a rating and Wi-Fi make the filtered list longer than a page.
        using (var scope = application.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var reviewer = await context.Users.FirstAsync(u => u.UserName == "reviewer1");
            var places = Enumerable.Range(1, 11)
                .Select(number => NewPlace($"Rated {number:00}", null, isPublic: true, wifi: true, outlets: true))
                .ToList();
            context.StudyPlaces.AddRange(places);
            await context.SaveChangesAsync();
            context.Reviews.AddRange(places.Select(place => NewReview(place.Id, reviewer.Id, 5)));
            await context.SaveChangesAsync();
        }

        var page = await anonymous.GetStringAsync("/StudyPlaces?search=r&typeId=1&outlets=true&minRating=4.5&sort=MostReviewed");
        var links = PageLinks(page);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(links, Is.Not.Empty);
            Assert.That(links.Select(q => q["search"]), Is.All.EqualTo("r"));
            Assert.That(links.Select(q => q["typeId"]), Is.All.EqualTo("1"));
            Assert.That(links.Select(q => q["outlets"]), Is.All.EqualTo("true"));
            Assert.That(links.Select(q => q["minRating"]), Is.All.EqualTo("4.5"));
            Assert.That(links.Select(q => q["sort"]), Is.All.EqualTo("MostReviewed"));
        }
    }

    [Test]
    public async Task FollowingTheNextLink_ShowsEveryMatchOnceInTheChosenOrder()
    {
        var url = "/StudyPlaces?wifi=true&mine=true&sort=NameDescending";
        var shown = new List<string>();

        for (var number = 1; number <= 2; number++)
        {
            var page = await clientA.GetStringAsync(url);
            shown.AddRange(PlaceNames(page));

            var next = Regex.Match(page, "aria-label=\"Next page\" href=\"([^\"]+)\"");
            Assert.That(next.Success, Is.EqualTo(number == 1), $"Next link on page {number}");
            url = WebUtility.HtmlDecode(next.Groups[1].Value);
        }

        var expected = new[] { "Echo mine", "Alpha" }
            .Concat(Enumerable.Range(1, 12).Select(n => $"Filler {n:00}"))
            .OrderByDescending(name => name, StringComparer.Ordinal)
            .ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shown, Has.Count.EqualTo(14).And.Unique);
            Assert.That(shown, Is.EqualTo(expected));
        }
    }

    [Test]
    public async Task WhenNothingMatches_TheEmptyStateOffersToClearTheFilters()
    {
        var page = await clientA.GetStringAsync("/StudyPlaces?wifi=true&search=Charlie");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("No study places match your search."));
            Assert.That(page, Does.Contain("<a href=\"/StudyPlaces\">Clear the filters</a>"));
            Assert.That(page, Does.Not.Contain("places found."));
            Assert.That(page, Does.Not.Contain("<table"));
        }
    }

    [Test]
    public async Task OnlyFilters_WithoutASearch_AlsoGiveTheEmptyState()
    {
        var page = await anonymous.GetStringAsync("/StudyPlaces?minRating=4.5&outlets=true&sort=HighestRated&wifi=true");

        // Alpha has the rating, Wi-Fi and outlets, so it is the only match.
        Assert.That(PlaceNames(page), Is.EqualTo(new[] { "Alpha" }));

        var none = await anonymous.GetStringAsync("/StudyPlaces?minRating=4.5&outlets=true&search=Bravo");

        Assert.That(none, Does.Contain("No study places match your search."));
    }

    [Test]
    public async Task OneMatchIsCountedInTheSingular()
    {
        var page = await anonymous.GetStringAsync("/StudyPlaces?search=Charlie");

        Assert.That(page, Does.Contain("1 place found."));
    }

    [Test]
    public async Task SearchFormAndClearLink_StartFromTheFirstPageWithDefaultFilters()
    {
        var page = await clientA.GetStringAsync("/StudyPlaces?wifi=true&sort=HighestRated&page=2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Match("<form[^>]*action=\"/StudyPlaces\"[^>]*method=\"get\"|<form[^>]*method=\"get\"[^>]*action=\"/StudyPlaces\""));
            Assert.That(page, Does.Not.Contain("name=\"page\""));
            Assert.That(page, Does.Match("href=\"/StudyPlaces\">Clear</a>"));
        }
    }

    [Test]
    public async Task APrivatePlaceOfAnotherUser_NeverAppears_WhateverTheQuery()
    {
        var queries = new[]
        {
            "?wifi=true", "?sort=MostReviewed", "?sort=HighestRated&minRating=3", "?favorites=true", "?mine=true", "?search=Delta"
        };

        foreach (var query in queries)
        {
            var forA = await clientA.GetStringAsync("/StudyPlaces" + query);
            var forAnonymous = await anonymous.GetStringAsync("/StudyPlaces" + query);

            Assert.That(PlaceNames(forA), Does.Not.Contain("Delta secret"), query);
            Assert.That(PlaceNames(forAnonymous), Does.Not.Contain("Delta secret").And.Not.Contain("Echo mine"), query);
        }
    }

    private static StudyPlace NewPlace(string name, string? ownerId, bool isPublic, bool wifi, bool outlets) => new()
    {
        Name = name,
        Location = "Main Street 1",
        PlaceTypeId = 1,
        OwnerId = ownerId,
        IsPublic = isPublic,
        HasWifi = wifi,
        HasPowerOutlets = outlets
    };

    private static Review NewReview(int placeId, string userId, int rating) => new()
    {
        StudyPlaceId = placeId,
        UserId = userId,
        Rating = rating,
        Comment = "A fair opinion",
        CreatedOnUtc = DateTime.UtcNow
    };

    // The names of the places in the table, in the order they are shown.
    private static List<string> PlaceNames(string html)
        => Regex.Matches(html, "<td class=\"text-break\">\\s*([^<\\r\\n]+?)\\s*(?:<|\\r|\\n)")
            .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
            .ToList();

    private static List<Dictionary<string, string>> PageLinks(string html)
        => Regex.Matches(html, "class=\"page-link\"[^>]*href=\"([^\"]+)\"")
            .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
            .Where(href => href.StartsWith("/StudyPlaces?"))
            .Select(href => QueryHelpers.ParseQuery(href["/StudyPlaces".Length..])
                .ToDictionary(pair => pair.Key, pair => pair.Value.ToString()))
            .ToList();
}
