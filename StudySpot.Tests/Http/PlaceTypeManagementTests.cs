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
public class PlaceTypeManagementTests
{
    private const string Member = "member@example.test";
    private const string Admin = "admin@example.test";
    private const string List = "/Admin/PlaceTypes";

    // The seeded types. The last one is used by no seeded place.
    private const int LibraryTypeId = 1;
    private const int OtherTypeId = 5;

    private static readonly string[] SeededNames = { "Cafe", "Home", "Library", "Other", "University" };

    private StudySpotApplication application = null!;
    private HttpClient admin = null!;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        await AddUsersAsync(application);
        admin = await application.CreateClientForAsync(Admin);
    }

    [TearDown]
    public void TearDown()
    {
        admin.Dispose();
        application.Dispose();
    }

    [TestCase(List)]
    [TestCase("/Admin/PlaceTypes/Create")]
    [TestCase("/Admin/PlaceTypes/Edit/5")]
    [TestCase("/Admin/PlaceTypes/Delete/5")]
    public async Task Pages_AreForAdministratorsOnly(string url)
    {
        using var anonymous = application.CreateAnonymousClient();
        using var member = await application.CreateClientForAsync(Member);

        using var forVisitor = await anonymous.GetAsync(url);
        using var forMember = await member.GetAsync(url);
        using var denied = await member.GetAsync(forMember.Headers.Location);
        using var forAdmin = await admin.GetAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forVisitor.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
            Assert.That(forMember.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"));
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(forAdmin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [TestCase("/Admin/PlaceTypes/Create")]
    [TestCase("/Admin/PlaceTypes/Edit/5")]
    [TestCase("/Admin/PlaceTypes/Delete/5")]
    public async Task Changes_AreForAdministratorsOnly(string url)
    {
        using var anonymous = application.CreateAnonymousClient();
        using var member = await application.CreateClientForAsync(Member);
        var fields = new Dictionary<string, string> { ["Name"] = "Lab" };

        using var forVisitor = await PostAsync(anonymous, url, "/Account/Login", fields);
        using var forMember = await PostAsync(member, url, "/StudyPlaces/Create", fields);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forVisitor.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
            Assert.That(forMember.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"));
            Assert.That(await NamesAsync(), Is.EqualTo(SeededNames));
        }
    }

    [TestCase("/Admin/PlaceTypes/Create")]
    [TestCase("/Admin/PlaceTypes/Edit/5")]
    [TestCase("/Admin/PlaceTypes/Delete/5")]
    public async Task Changes_WithoutTheAntiForgeryToken_AreRefused(string url)
    {
        using var response = await admin.PostAsync(url, new FormUrlEncodedContent(
            new Dictionary<string, string> { ["Name"] = "Lab" }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await NamesAsync(), Is.EqualTo(SeededNames));
        }
    }

    [Test]
    public async Task TheList_ShowsTotalsAndNothingAboutThePlaces()
    {
        await AddPlaceAsync(application, "Secret attic", OtherTypeId);

        var page = await admin.GetStringAsync(List);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("<title>Place types - StudySpot</title>"));
            Assert.That(PlacesIn(page, "Other"), Is.EqualTo(1));
            Assert.That(PlacesIn(page, "Library"), Is.EqualTo(1));
            Assert.That(page, Does.Contain("including private ones").And.Contain("public places only"));
            Assert.That(page, Does.Not.Contain("Secret attic").And.Not.Contain("Hidden Street").And.Not.Contain(Member));
            Assert.That(page, Does.Contain("href=\"/Admin/PlaceTypes/Create\"")
                .And.Contain("href=\"/Admin/PlaceTypes/Edit/5\"")
                .And.Contain("href=\"/Admin/PlaceTypes/Delete/5\"")
                .And.Contain("href=\"/Admin\">Back to administration</a>"));
            // The links of the layout stay outside of the area.
            Assert.That(page, Does.Contain("href=\"/StudyPlaces\"").And.Not.Contain("href=\"/Admin/StudyPlaces"));
        }
    }

    [Test]
    public async Task TheDashboard_LinksToTheList()
    {
        var page = await admin.GetStringAsync("/Admin");

        Assert.That(page, Does.Contain("href=\"/Admin/PlaceTypes\">Manage place types</a>"));
    }

    [Test]
    public async Task TheList_HasPagesOfTen()
    {
        using (var scope = application.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            context.PlaceTypes.AddRange(Enumerable.Range(1, 6).Select(n => new PlaceType { Name = $"Type {n}" }));
            await context.SaveChangesAsync();
        }

        var first = await admin.GetStringAsync(List);
        var second = await admin.GetStringAsync($"{List}?page=2");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Does.Contain("href=\"/Admin/PlaceTypes?page=2\"").And.Not.Contain(">University</th>"));
            Assert.That(second, Does.Contain(">University</th>").And.Not.Contain(">Cafe</th>"));
        }
    }

    [Test]
    public async Task ANewType_CanBeChosenAndSearched()
    {
        using var response = await PostAsync(admin, $"{List}/Create", new() { ["Name"] = "  Coworking  " });
        var list = await admin.GetStringAsync(response.Headers.Location);
        var createPlace = await admin.GetStringAsync("/StudyPlaces/Create");
        var places = await admin.GetStringAsync("/StudyPlaces");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(List));
            Assert.That(list, Does.Contain("The place type was added.").And.Contain(">Coworking</th>"));
            Assert.That(createPlace, Does.Match("<option value=\"\\d+\">Coworking</option>"));
            Assert.That(places, Does.Match("<option value=\"\\d+\">Coworking</option>"));
        }
    }

    [TestCase("/Admin/PlaceTypes/Create", "", "The Name field is required.")]
    [TestCase("/Admin/PlaceTypes/Create", "     ", "The Name field is required.")]
    [TestCase("/Admin/PlaceTypes/Create", "1234567890123456789012345678901", "can be at most 30 characters")]
    [TestCase("/Admin/PlaceTypes/Create", "  lIBRARY ", "A place type with this name already exists.")]
    [TestCase("/Admin/PlaceTypes/Edit/5", "   ", "The Name field is required.")]
    [TestCase("/Admin/PlaceTypes/Edit/5", "1234567890123456789012345678901", "can be at most 30 characters")]
    [TestCase("/Admin/PlaceTypes/Edit/5", "CAFE", "A place type with this name already exists.")]
    public async Task AnInvalidName_IsExplainedAtTheField(string url, string name, string message)
    {
        using var response = await PostAsync(admin, url, new() { ["Name"] = name });
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(Regex.Match(page, "data-valmsg-for=\"Name\"[^>]*>(.*?)</span>").Groups[1].Value,
                Does.Contain(message));
            // The entered value stays in the field.
            Assert.That(page, Does.Contain($"value=\"{name}\""));
            Assert.That(await NamesAsync(), Is.EqualTo(SeededNames));
        }
    }

    [Test]
    public async Task ANameWithMarkup_IsShownAsText()
    {
        using var response = await PostAsync(admin, $"{List}/Create", new() { ["Name"] = "<b>Lab</b>" });
        var page = await admin.GetStringAsync(List);

        Assert.That(page, Does.Contain("&lt;b&gt;Lab&lt;/b&gt;").And.Not.Contain("<b>Lab</b>"));
    }

    [Test]
    public async Task Renaming_IsShownEverywhereAndChangesOnlyTheName()
    {
        var form = await admin.GetStringAsync($"{List}/Edit/{LibraryTypeId}");

        using var response = await PostAsync(admin, $"{List}/Edit/{LibraryTypeId}", new()
        {
            ["Name"] = "Reading room",
            // None of these is accepted from the request.
            ["Id"] = "2",
            ["PlacesCount"] = "0",
            ["StudyPlaces[0].Id"] = "3"
        });
        var list = await admin.GetStringAsync(response.Headers.Location);
        var details = await admin.GetStringAsync("/StudyPlaces/Details/1");
        var filtered = await admin.GetStringAsync($"/StudyPlaces?typeId={LibraryTypeId}");
        var dashboard = await admin.GetStringAsync("/Admin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(form, Does.Contain("value=\"Library\""));
            Assert.That(list, Does.Contain("The place type was updated."));
            Assert.That(details, Does.Contain("Reading room"));
            Assert.That(filtered, Does.Contain("City Library Reading Room").And.Contain(">Reading room</option>"));
            Assert.That(dashboard, Does.Contain(">Reading room</th>"));
            Assert.That(await NamesAsync(), Is.EqualTo(new[] { "Cafe", "Home", "Other", "Reading room", "University" }));
            Assert.That(await TypeOfPlaceAsync(1), Is.EqualTo(LibraryTypeId));
            Assert.That(await TypeOfPlaceAsync(3), Is.EqualTo(3));
        }
    }

    [TestCase("Edit/999")]
    [TestCase("Edit/abc")]
    [TestCase("Edit")]
    [TestCase("Delete/999")]
    [TestCase("Delete/abc")]
    [TestCase("Delete")]
    public async Task AMissingType_IsNotFound(string address)
    {
        using var page = await admin.GetAsync($"{List}/{address}");
        using var post = await PostAsync(admin, $"{List}/{address}", new() { ["Name"] = "Lab" });
        // An invalid name for a missing type does not show a form either.
        using var invalid = await PostAsync(admin, $"{List}/{address}", new() { ["Name"] = "" });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(post.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await NamesAsync(), Is.EqualTo(SeededNames));
        }
    }

    [Test]
    public async Task AnUnusedType_IsDeletedOnlyByTheForm()
    {
        var confirmation = await admin.GetStringAsync($"{List}/Delete/{OtherTypeId}");
        var namesAfterOpening = await NamesAsync();

        using var response = await PostAsync(admin, $"{List}/Delete/{OtherTypeId}", new());
        var list = await admin.GetStringAsync(response.Headers.Location);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(confirmation, Does.Contain("Are you sure").And.Contain("class=\"btn btn-danger\">Delete</button>"));
            Assert.That(namesAfterOpening, Is.EqualTo(SeededNames));
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(List));
            Assert.That(list, Does.Contain("The place type was deleted.").And.Not.Contain(">Other</th>"));
            Assert.That(await NamesAsync(), Does.Not.Contain("Other"));
        }
    }

    [Test]
    public async Task AUsedType_IsExplainedAndKept()
    {
        var confirmation = await admin.GetStringAsync($"{List}/Delete/{LibraryTypeId}");

        using var response = await PostAsync(admin, $"{List}/Delete/{LibraryTypeId}", new());
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            foreach (var shown in new[] { confirmation, page })
            {
                Assert.That(shown, Does.Contain("because study places still use it"));
                Assert.That(shown, Does.Not.Contain("btn-danger").And.Not.Contain("Are you sure"));
            }

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await NamesAsync(), Is.EqualTo(SeededNames));
            Assert.That(await TypeOfPlaceAsync(1), Is.EqualTo(LibraryTypeId));
        }
    }

    [Test]
    public async Task ATypeThatGetsUsedAfterTheConfirmationWasOpened_IsKept()
    {
        var confirmation = await admin.GetStringAsync($"{List}/Delete/{OtherTypeId}");
        await AddPlaceAsync(application, "Secret attic", OtherTypeId);

        using var response = await PostAsync(admin, $"{List}/Delete/{OtherTypeId}", new());
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(confirmation, Does.Contain("btn-danger"));
            Assert.That(page, Does.Contain("because study places still use it").And.Not.Contain("Secret attic"));
            Assert.That(await NamesAsync(), Does.Contain("Other"));
        }
    }

    [Test]
    public async Task TheOnlyType_IsExplainedAndKept()
    {
        using (var scope = application.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            await context.StudyPlaces.ExecuteDeleteAsync();
            await context.PlaceTypes.Where(t => t.Id != OtherTypeId).ExecuteDeleteAsync();
        }

        using var response = await PostAsync(admin, $"{List}/Delete/{OtherTypeId}", new());
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(page, Does.Contain("because it is the only one").And.Not.Contain("btn-danger"));
            Assert.That(await NamesAsync(), Is.EqualTo(new[] { "Other" }));
        }
    }

    [TestCase("/StudyPlaces/Create")]
    [TestCase("/StudyPlaces/Edit/{0}")]
    public async Task APlaceWhoseTypeIsDeletedWhileItIsSaved_AsksForAnotherType(string address)
    {
        // Runs after the controller has found the type and before the place is saved.
        var deletion = new BeforeCommandInterceptor("UPDATE \"PlaceTypes\"",
            command => BeforeCommandInterceptor.Execute(command, "DELETE FROM \"PlaceTypes\" WHERE \"Id\" = 5"));
        using var host = new StudySpotApplication { Interceptor = deletion };
        await AddUsersAsync(host);
        using var member = await host.CreateClientForAsync(Member);
        var url = string.Format(address, await AddPlaceAsync(host, "Secret attic", LibraryTypeId));

        using var response = await PostAsync(member, url, url, new()
        {
            ["Name"] = "Cellar",
            ["Location"] = "Main Street 1",
            ["PlaceTypeId"] = OtherTypeId.ToString()
        });
        var page = await response.Content.ReadAsStringAsync();

        using var scope = host.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(deletion.HasRun, Is.True);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("Please select a valid place type.").And.Contain("value=\"Cellar\""));
            Assert.That(await context.StudyPlaces.AnyAsync(p => p.Name == "Cellar"), Is.False);
        }
    }

    private static async Task AddUsersAsync(StudySpotApplication host)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var (email, role) in new[] { (Member, RoleConstants.User), (Admin, RoleConstants.Administrator) })
        {
            var user = new ApplicationUser { Id = email, UserName = email, Email = email };

            Assert.That((await users.CreateAsync(user)).Succeeded, Is.True);
            Assert.That((await users.AddToRoleAsync(user, role)).Succeeded, Is.True);
        }
    }

    // A private place of the member.
    private static async Task<int> AddPlaceAsync(StudySpotApplication host, string name, int placeTypeId)
    {
        using var scope = host.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        var place = new StudyPlace { Name = name, Location = "Hidden Street 7", PlaceTypeId = placeTypeId, OwnerId = Member };
        context.StudyPlaces.Add(place);
        await context.SaveChangesAsync();

        return place.Id;
    }

    private async Task<List<string>> NamesAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.PlaceTypes.OrderBy(t => t.Name).Select(t => t.Name).ToListAsync();
    }

    private async Task<int> TypeOfPlaceAsync(int placeId)
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        return await context.StudyPlaces.Where(p => p.Id == placeId).Select(p => p.PlaceTypeId).SingleAsync();
    }

    // The pages of a missing type have no token, so it comes from the form for a new type.
    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, Dictionary<string, string> fields)
        => PostAsync(client, url, $"{List}/Create", fields);

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, string tokenPage, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(tokenPage);
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(url, new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }

    private static int PlacesIn(string page, string placeType)
    {
        var match = Regex.Match(page, $">{placeType}</th>\\s*<td class=\"text-end\">(\\d+)</td>");

        Assert.That(match.Success, Is.True, placeType);

        return int.Parse(match.Groups[1].Value);
    }
}
