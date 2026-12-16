using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class AuthorizationTests
{
    private const string UserA = "anna";
    private const string UserB = "boris";
    private const string Admin = "admin";

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private HttpClient clientA = null!;
    private HttpClient clientB = null!;
    private Dictionary<string, string> userIds = null!;

    private int publicPlaceOfA;
    private int privatePlaceOfA;
    private int legacyPlace;
    private int sessionOfA;
    private int sessionOfB;
    private int legacySession;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        userIds = new Dictionary<string, string>();

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            foreach (var name in new[] { UserA, UserB, Admin })
            {
                var user = new ApplicationUser { UserName = name, Email = $"{name}@example.test" };
                await users.CreateAsync(user);
                userIds[name] = user.Id;
            }

            await users.AddToRoleAsync((await users.FindByNameAsync(Admin))!, RoleConstants.Administrator);

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            publicPlaceOfA = await AddPlaceAsync(context, "Anna public", userIds[UserA], isPublic: true);
            privatePlaceOfA = await AddPlaceAsync(context, "Anna private", userIds[UserA], isPublic: false);
            legacyPlace = await AddPlaceAsync(context, "Legacy private", ownerId: null, isPublic: false);
            sessionOfA = await AddSessionAsync(context, publicPlaceOfA, userIds[UserA], 111, "Notes of Anna");
            sessionOfB = await AddSessionAsync(context, publicPlaceOfA, userIds[UserB], 222, "Notes of Boris");
            legacySession = await AddSessionAsync(context, publicPlaceOfA, ownerId: null, 333, "Notes without owner");
        }

        anonymous = application.CreateAnonymousClient();
        clientA = await application.CreateClientForAsync(UserA);
        clientB = await application.CreateClientForAsync(UserB);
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
    public async Task Anonymous_SeesPublicPlacesOnly()
    {
        var home = await anonymous.GetStringAsync("/");
        var list = await anonymous.GetStringAsync("/StudyPlaces");
        var search = await anonymous.GetStringAsync("/StudyPlaces?search=private");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(home, Does.Not.Contain("Recent study sessions"));
            Assert.That(list, Does.Contain("Anna public").And.Contain("City Library Reading Room"));
            Assert.That(list, Does.Not.Contain("Anna private").And.Not.Contain("Legacy private"));
            Assert.That(search, Does.Contain("No study places match your search."));
        }
    }

    [Test]
    public async Task Anonymous_SeesNoPersonalDataOrActionsOnAPublicPlace()
    {
        var details = await anonymous.GetStringAsync($"/StudyPlaces/Details/{publicPlaceOfA}");

        Assert.That(details, Does.Contain("Anna public")
            .And.Not.Contain("study sessions")
            .And.Not.Contain("study time")
            .And.Not.Contain("/StudySessions")
            .And.Not.Contain("/StudyPlaces/Edit")
            .And.Not.Contain("/StudyPlaces/Delete"));
    }

    [TestCase("/StudyPlaces/Create")]
    [TestCase("/StudyPlaces/Edit/1")]
    [TestCase("/StudyPlaces/Delete/1")]
    [TestCase("/StudySessions")]
    [TestCase("/StudySessions/Create")]
    [TestCase("/StudySessions/Delete/1")]
    public async Task Anonymous_IsSentToTheLoginPage(string url)
    {
        using var response = await anonymous.GetAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
        }
    }

    [TestCase("/StudyPlaces/Create")]
    [TestCase("/StudyPlaces/Edit/1")]
    [TestCase("/StudyPlaces/Delete/1")]
    [TestCase("/StudySessions/Create")]
    [TestCase("/StudySessions/Delete/1")]
    public async Task Anonymous_CannotChangeAnything(string url)
    {
        using var response = await anonymous.PostAsync(url, new FormUrlEncodedContent(PlaceForm("Intruder")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await CountAsync(c => c.StudyPlaces), Is.EqualTo(7));
            Assert.That(await CountAsync(c => c.StudySessions), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task PrivatePlace_IsNotFoundForAnyoneButItsOwner()
    {
        using var administrator = await application.CreateClientForAsync(Admin);

        foreach (var id in new[] { privatePlaceOfA, legacyPlace })
        {
            foreach (var client in new[] { anonymous, clientB, administrator })
            {
                Assert.That(await StatusAsync(client, $"/StudyPlaces/Details/{id}"), Is.EqualTo(HttpStatusCode.NotFound));
            }
        }

        Assert.That(await StatusAsync(clientA, $"/StudyPlaces/Details/{privatePlaceOfA}"), Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase(UserB)]
    [TestCase(Admin)]
    public async Task RecordsOfOthers_CannotBeOpenedOrChanged(string userName)
    {
        using var client = await application.CreateClientForAsync(userName);
        var urls = new[]
        {
            $"/StudyPlaces/Edit/{publicPlaceOfA}", $"/StudyPlaces/Delete/{publicPlaceOfA}",
            $"/StudyPlaces/Edit/{privatePlaceOfA}", $"/StudyPlaces/Delete/{privatePlaceOfA}",
            $"/StudyPlaces/Edit/{legacyPlace}", $"/StudyPlaces/Delete/{legacyPlace}",
            $"/StudySessions/Delete/{sessionOfA}", $"/StudySessions/Delete/{legacySession}"
        };

        using (Assert.EnterMultipleScope())
        {
            foreach (var url in urls)
            {
                using var post = await PostAsync(client, url, PlaceForm("Intruder"));

                Assert.That(await StatusAsync(client, url), Is.EqualTo(HttpStatusCode.NotFound), $"GET {url}");
                Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), $"POST {url}");
            }

            Assert.That(await CountAsync(c => c.StudyPlaces.Where(p => p.Name == "Intruder")), Is.Zero);
            Assert.That(await CountAsync(c => c.StudyPlaces), Is.EqualTo(7));
            Assert.That(await CountAsync(c => c.StudySessions), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task PrivatePlaceOfAnotherUser_CannotBeUsedForSessions()
    {
        using var post = await PostAsync(clientB, "/StudySessions/Create", SessionForm(privatePlaceOfA));
        var form = await clientB.GetStringAsync("/StudySessions/Create");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await StatusAsync(clientB, $"/StudySessions/Create?placeId={privatePlaceOfA}"), Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await StatusAsync(clientB, $"/StudySessions?placeId={privatePlaceOfA}"), Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(form, Does.Contain("Anna public").And.Not.Contain("Anna private").And.Not.Contain("Legacy private"));
            Assert.That(await post.Content.ReadAsStringAsync(), Does.Contain("Please select a valid place."));
            Assert.That(await CountAsync(c => c.StudySessions), Is.EqualTo(3));
        }
    }

    // The home page shows hours and minutes, the history only minutes.
    [TestCase("/", "3 h 42 min", "1 h 51 min", "5 h 33 min")]
    [TestCase("/StudySessions", "222 min", "111 min", "333 min")]
    public async Task SessionPages_ShowOnlyTheSessionsOfTheUser(string url, string own, string ofOther, string ownerless)
    {
        var page = await clientB.GetStringAsync(url);

        Assert.That(page, Does.Contain(own).And.Not.Contain(ofOther).And.Not.Contain(ownerless));
    }

    [Test]
    public async Task PublicPlace_ShowsEachUserOnlyTheirOwnTotalsAndActions()
    {
        var pageOfA = await clientA.GetStringAsync($"/StudyPlaces/Details/{publicPlaceOfA}");
        var pageOfB = await clientB.GetStringAsync($"/StudyPlaces/Details/{publicPlaceOfA}");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pageOfA, Does.Contain("111 min").And.Contain("/StudyPlaces/Edit/"));
            Assert.That(pageOfB, Does.Contain("222 min").And.Not.Contain("/StudyPlaces/Edit/").And.Not.Contain("/StudyPlaces/Delete/"));
        }
    }

    [Test]
    public async Task Create_IgnoresSubmittedOwnershipAndDefaultsToPrivate()
    {
        var placeForm = PlaceForm("Place of Boris");
        placeForm["OwnerId"] = placeForm["UserId"] = placeForm["Owner.Id"] = userIds[UserA];
        placeForm["Id"] = privatePlaceOfA.ToString();
        var sessionForm = SessionForm(publicPlaceOfA);
        sessionForm["OwnerId"] = sessionForm["UserId"] = sessionForm["Owner.Id"] = userIds[UserA];

        using var placeResponse = await PostAsync(clientB, "/StudyPlaces/Create", placeForm);
        using var sessionResponse = await PostAsync(clientB, "/StudySessions/Create", sessionForm);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(placeResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(sessionResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await CountAsync(c => c.StudyPlaces.Where(p => p.Name == "Place of Boris" && p.OwnerId == userIds[UserB] && !p.IsPublic)), Is.EqualTo(1));
            Assert.That(await CountAsync(c => c.StudySessions.Where(s => s.OwnerId == userIds[UserB])), Is.EqualTo(2));
            Assert.That(await CountAsync(c => c.StudySessions.Where(s => s.OwnerId == userIds[UserA])), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Edit_IgnoresSubmittedOwnership()
    {
        var form = PlaceForm("Renamed by Anna");
        form["OwnerId"] = form["Owner.Id"] = userIds[UserB];
        form["Id"] = publicPlaceOfA.ToString();

        using var response = await PostAsync(clientA, $"/StudyPlaces/Edit/{privatePlaceOfA}", form);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await CountAsync(c => c.StudyPlaces.Where(p => p.Id == privatePlaceOfA && p.Name == "Renamed by Anna" && p.OwnerId == userIds[UserA])), Is.EqualTo(1));
            Assert.That(await CountAsync(c => c.StudyPlaces.Where(p => p.Id == publicPlaceOfA && p.Name == "Anna public")), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Delete_OfAPlaceUsedByOthers_ExplainsWhyWithoutDetails()
    {
        using var response = await PostAsync(clientA, $"/StudyPlaces/Delete/{publicPlaceOfA}", new Dictionary<string, string>());
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("This place cannot be deleted").And.Not.Contain("btn-danger"));
            Assert.That(page, Does.Not.Contain("Boris").And.Not.Contain(UserB));
            Assert.That(await CountAsync(c => c.StudySessions), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task Edit_HidingAPlaceUsedByOthers_ShowsAValidationMessage()
    {
        using var response = await PostAsync(clientA, $"/StudyPlaces/Edit/{publicPlaceOfA}", PlaceForm("Hidden"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("This place has to stay public"));
            Assert.That(await CountAsync(c => c.StudyPlaces.Where(p => p.Id == publicPlaceOfA && p.IsPublic && p.Name == "Anna public")), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task Owner_CanDeleteAPlaceTogetherWithTheirOwnSessions()
    {
        using var session = await PostAsync(clientA, "/StudySessions/Create", SessionForm(privatePlaceOfA));
        using var response = await PostAsync(clientA, $"/StudyPlaces/Delete/{privatePlaceOfA}", new Dictionary<string, string>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await CountAsync(c => c.StudyPlaces.Where(p => p.Id == privatePlaceOfA)), Is.Zero);
            Assert.That(await CountAsync(c => c.StudySessions), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task SignedInUser_StillNeedsAnAntiforgeryToken()
    {
        using var response = await clientB.PostAsync(
            $"/StudySessions/Delete/{sessionOfB}",
            new FormUrlEncodedContent(new Dictionary<string, string>()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await CountAsync(c => c.StudySessions), Is.EqualTo(3));
        }
    }

    private static Dictionary<string, string> PlaceForm(string name)
        => new() { ["Name"] = name, ["Location"] = "Main Street 1", ["PlaceTypeId"] = "1" };

    private static Dictionary<string, string> SessionForm(int placeId)
        => new() { ["StudyPlaceId"] = placeId.ToString(), ["Date"] = "2026-03-10", ["DurationMinutes"] = "60" };

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);

        return response.StatusCode;
    }

    // The token belongs to the user and not to the form, so any form gives a valid one.
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, Dictionary<string, string> fields)
    {
        var form = await client.GetStringAsync("/StudyPlaces/Create");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(
            url,
            new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }

    private async Task<int> CountAsync<T>(Func<StudySpotDbContext, IQueryable<T>> query)
    {
        using var scope = application.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<StudySpotDbContext>()).CountAsync();
    }

    private static async Task<int> AddPlaceAsync(StudySpotDbContext context, string name, string? ownerId, bool isPublic)
    {
        var place = new StudyPlace { Name = name, Location = "Main Street 1", PlaceTypeId = 1, OwnerId = ownerId, IsPublic = isPublic };
        context.StudyPlaces.Add(place);
        await context.SaveChangesAsync();

        return place.Id;
    }

    private static async Task<int> AddSessionAsync(StudySpotDbContext context, int placeId, string? ownerId, int minutes, string notes)
    {
        var session = new StudySession
        {
            StudyPlaceId = placeId,
            OwnerId = ownerId,
            Date = new DateOnly(2026, 3, 10),
            DurationMinutes = minutes,
            Notes = notes
        };
        context.StudySessions.Add(session);
        await context.SaveChangesAsync();

        return session.Id;
    }
}
