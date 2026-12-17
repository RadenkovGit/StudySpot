using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Admin;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class AdminAreaTests
{
    private const string Password = "Test-Passw0rd";
    private const string Member = "member@example.test";
    private const string Admin = "admin@example.test";
    private const string Both = "both@example.test";
    private const string NoRole = "norole@example.test";

    private StudySpotApplication application = null!;
    private HttpClient anonymous = null!;
    private Dictionary<string, string> userIds = null!;
    private string memberPasswordHash = null!;
    private int privatePlaceOfMember;

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        userIds = new Dictionary<string, string>();

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await AddUserAsync(users, Member, RoleConstants.User);
            await AddUserAsync(users, Admin, RoleConstants.Administrator);
            await AddUserAsync(users, Both, RoleConstants.User, RoleConstants.Administrator);
            await AddUserAsync(users, NoRole);
            memberPasswordHash = (await users.FindByNameAsync(Member))!.PasswordHash!;

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var hidden = new StudyPlace
            {
                Name = "Secret attic",
                Location = "Hidden Street 7",
                Notes = "Key under the mat",
                PlaceTypeId = 1,
                OwnerId = userIds[Member]
            };
            context.StudyPlaces.Add(hidden);
            context.StudySessions.Add(new StudySession
            {
                StudyPlace = hidden,
                Date = new DateOnly(2026, 3, 10),
                DurationMinutes = 437,
                Notes = "Preparing the secret exam",
                OwnerId = userIds[Member]
            });
            context.Favorites.Add(new Favorite { UserId = userIds[Member], StudyPlaceId = 1 });
            context.Reviews.Add(new Review
            {
                UserId = userIds[Member],
                StudyPlaceId = 2,
                Rating = 4,
                Comment = "Confidential opinion of the member."
            });
            context.StudyGoals.Add(new StudyGoal
            {
                UserId = userIds[Member],
                WeekStartDate = new DateOnly(2026, 3, 16),
                TargetMinutes = 1234
            });
            await context.SaveChangesAsync();
            privatePlaceOfMember = hidden.Id;
        }

        anonymous = application.CreateAnonymousClient();
    }

    [TearDown]
    public void TearDown()
    {
        anonymous.Dispose();
        application.Dispose();
    }

    [TestCase("/Admin", "%2FAdmin")]
    [TestCase("/Admin/Dashboard", "%2FAdmin%2FDashboard")]
    [TestCase("/Admin/Dashboard/Index", "%2FAdmin%2FDashboard%2FIndex")]
    [TestCase("/admin", "%2Fadmin")]
    public async Task Visitors_AreSentToTheLoginPageWithTheWayBack(string url, string returnUrl)
    {
        using var response = await anonymous.GetAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.PathAndQuery, Is.EqualTo($"/Account/Login?ReturnUrl={returnUrl}"));
        }
    }

    [TestCase(Member, "/Admin")]
    [TestCase(Member, "/Admin/Dashboard")]
    [TestCase(Member, "/Admin/Dashboard/Index")]
    [TestCase(NoRole, "/Admin")]
    public async Task UsersWithoutTheRole_GetAccessDenied(string userName, string url)
    {
        using var client = await application.CreateClientForAsync(userName);

        using var response = await client.GetAsync(url);
        using var target = await client.GetAsync(response.Headers.Location);
        var page = await target.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"));
            Assert.That(target.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(page, Does.Contain("Access denied").And.Not.Contain("Registered users"));
        }
    }

    [Test]
    public async Task RolesAndUsersSentWithTheRequest_AreIgnored()
    {
        using var client = await application.CreateClientForAsync(Member);
        var query = $"?role={RoleConstants.Administrator}&IsAdministrator=true&userId={userIds[Admin]}";

        using var response = await client.GetAsync("/Admin" + query);

        Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"));
    }

    [TestCase(Admin, "/Admin")]
    [TestCase(Admin, "/Admin/Dashboard")]
    [TestCase(Admin, "/Admin/Dashboard/Index")]
    [TestCase(Both, "/Admin")]
    public async Task Administrators_SeeTheDashboard(string userName, string url)
    {
        using var client = await application.CreateClientForAsync(userName);

        using var response = await client.GetAsync(url);
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain("<title>Administration - StudySpot</title>"));
            Assert.That(CountIn(page, "Registered users"), Is.EqualTo(4));
            // The four seeded places are public.
            Assert.That(CountIn(page, "Public study places"), Is.EqualTo(4));
            Assert.That(CountIn(page, "Private study places"), Is.EqualTo(1));
            Assert.That(CountIn(page, "Study sessions"), Is.EqualTo(1));
            Assert.That(CountIn(page, "Reviews"), Is.EqualTo(1));
            Assert.That(CountIn(page, "Favorites"), Is.EqualTo(1));
            Assert.That(CountIn(page, "Study goals"), Is.EqualTo(1));
            Assert.That(CountIn(page, "Study place types"), Is.EqualTo(5));
            Assert.That(PublicPlacesOfType(page, "Library"), Is.EqualTo(1));
            Assert.That(PublicPlacesOfType(page, "Other"), Is.Zero);
        }
    }

    [Test]
    public async Task TheDashboard_ShowsTotalsOnly()
    {
        using var client = await application.CreateClientForAsync(Admin);

        var page = await client.GetStringAsync("/Admin");
        // Short numbers are looked for in the content only. Tokens and file hashes could contain them by chance.
        var content = Regex.Match(page, "<main[^>]*>.*</main>", RegexOptions.Singleline).Value;

        using (Assert.EnterMultipleScope())
        {
            foreach (var secret in new[]
            {
                "Secret attic", "Hidden Street", "Key under the mat", "Preparing the secret exam", "Confidential opinion",
                "City Library Reading Room", Member, Both, NoRole, userIds[Member], userIds[Admin], memberPasswordHash
            })
            {
                Assert.That(page, Does.Not.Contain(secret));
            }

            Assert.That(content, Does.Contain("Registered users")
                .And.Not.Contain("437")
                .And.Not.Contain("1234")
                .And.Not.Contain("2026-03"));
        }
    }

    [TestCase("/Dashboard")]
    [TestCase("/Dashboard/Index")]
    [TestCase("/Home/Dashboard")]
    [TestCase("/Admin/Home")]
    [TestCase("/Admin/StudyPlaces")]
    [TestCase("/Admin/Account/Login")]
    [TestCase("/Admin/Dashboard/Missing")]
    public async Task TheAreaAndTheOtherPages_DoNotShareAddresses(string url)
    {
        using var client = await application.CreateClientForAsync(Admin);

        foreach (var visitor in new[] { anonymous, client })
        {
            using var response = await visitor.GetAsync(url);
            var page = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
                Assert.That(page, Does.Contain("Page not found").And.Not.Contain("Registered users"));
                // The error page links out of the area.
                Assert.That(page, Does.Contain("href=\"/\"").And.Contain("href=\"/StudyPlaces\""));
            }
        }
    }

    [TestCase("/")]
    [TestCase("/StudyPlaces")]
    public async Task TheAdminLink_IsShownToAdministratorsOnly(string url)
    {
        using var member = await application.CreateClientForAsync(Member);
        using var admin = await application.CreateClientForAsync(Admin);

        var forVisitor = await anonymous.GetStringAsync(url);
        var forMember = await member.GetStringAsync(url);
        var forAdmin = await admin.GetStringAsync(url);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(forVisitor, Does.Not.Contain("href=\"/Admin\""));
            Assert.That(forMember, Does.Not.Contain("href=\"/Admin\""));
            Assert.That(LinkTo(forAdmin, "/Admin"), Does.Contain(">Admin</a>").And.Not.Contain("aria-current"));
        }
    }

    [TestCase("/Admin")]
    [TestCase("/admin/dashboard")]
    public async Task LinksAndFormsOfTheDashboard_LeaveTheArea(string url)
    {
        using var client = await application.CreateClientForAsync(Both);

        var page = await client.GetStringAsync(url);

        var links = Regex.Matches(page, "<a[^>]*href=\"(/[^\"]*)\"").Select(m => m.Groups[1].Value).Distinct();
        var forms = Regex.Matches(page, "<form[^>]*action=\"([^\"]*)\"").Select(m => m.Groups[1].Value);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(links, Is.EquivalentTo(new[]
            {
                "/", "/StudyPlaces", "/StudySessions", "/StudyGoals", "/Statistics", "/Favorites", "/Admin",
                "/Admin/ReviewReports", "/Admin/PlaceTypes"
            }));
            Assert.That(forms, Is.EqualTo(new[] { "/Account/Logout" }));
            Assert.That(LinkTo(page, "/Admin"), Does.Contain("aria-current=\"page\""));
            Assert.That(page, Does.Contain("Back to home"));
        }
    }

    [TestCase("/")]
    [TestCase("/StudyPlaces")]
    [TestCase("/StudySessions")]
    [TestCase("/StudyGoals")]
    [TestCase("/Statistics")]
    [TestCase("/Favorites")]
    public async Task Administrators_UseTheRestOfTheApplicationAsBefore(string url)
    {
        using var client = await application.CreateClientForAsync(Admin);

        using var response = await client.GetAsync(url);
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Not.Contain("Secret attic").And.Not.Contain("437 min"));
        }
    }

    [TestCase("/StudyPlaces/Details/{0}")]
    [TestCase("/StudyPlaces/Edit/{0}")]
    [TestCase("/StudyPlaces/Delete/{0}")]
    public async Task TheRole_GivesNoAccessToThePrivatePlaceOfAnotherUser(string address)
    {
        using var client = await application.CreateClientForAsync(Admin);

        using var response = await client.GetAsync(string.Format(address, privatePlaceOfMember));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase(Admin, HttpStatusCode.OK)]
    [TestCase(Member, HttpStatusCode.Forbidden)]
    public async Task SigningInFromTheAdminAddress_ReturnsThereWithTheRoleChecked(string email, HttpStatusCode status)
    {
        using var challenge = await anonymous.GetAsync("/Admin");
        var loginPage = await anonymous.GetStringAsync(challenge.Headers.Location);
        var action = WebUtility.HtmlDecode(Regex.Match(loginPage, "<form[^>]*action=\"(/Account/Login[^\"]*)\"").Groups[1].Value);

        using var login = await PostAsync(anonymous, action, loginPage, new() { ["Email"] = email, ["Password"] = Password });
        using var target = await anonymous.GetAsync(login.Headers.Location);

        Assert.That(login.Headers.Location?.OriginalString, Is.EqualTo("/Admin"));
        if (status == HttpStatusCode.OK)
        {
            Assert.That(target.StatusCode, Is.EqualTo(status));
        }
        else
        {
            using var denied = await anonymous.GetAsync(target.Headers.Location);
            Assert.That(denied.StatusCode, Is.EqualTo(status));
        }
    }

    [Test]
    public async Task LoggingOutOnTheDashboard_GoesHomeAndClosesTheArea()
    {
        using var client = await application.CreateClientForAsync(Admin);
        var dashboard = await client.GetStringAsync("/Admin");

        using var logout = await PostAsync(client, "/Account/Logout", dashboard, new());
        using var afterwards = await client.GetAsync("/Admin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logout.Headers.Location?.OriginalString, Is.EqualTo("/"));
            Assert.That(afterwards.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
        }
    }

    [Test]
    public async Task AFailureOfTheDashboard_ShowsTheErrorPage()
    {
        using var host = application.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddScoped<IAdminDashboardService, FailingDashboardService>()));
        using var client = host.CreateDefaultClient(new Uri("https://localhost"), new CookieContainerHandler());
        var loginPage = await client.GetStringAsync("/Account/Login");
        using var login = await PostAsync(client, "/Account/Login", loginPage, new() { ["Email"] = Admin, ["Password"] = Password });

        using var response = await client.GetAsync("/Admin");
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(page, Does.Contain("Something went wrong").And.Contain("href=\"/\"").And.Contain("href=\"/StudyPlaces\""));
            Assert.That(page, Does.Not.Contain("Thrown by the test").And.Not.Contain("InvalidOperationException"));
        }
    }

    private async Task AddUserAsync(UserManager<ApplicationUser> users, string email, params string[] roles)
    {
        var user = new ApplicationUser { UserName = email, Email = email };
        var result = await users.CreateAsync(user, Password);

        if (result.Succeeded && roles.Length > 0)
        {
            result = await users.AddToRolesAsync(user, roles);
        }

        Assert.That(result.Succeeded, Is.True);
        userIds[email] = user.Id;
    }

    // Sends the form with the anti-forgery token of the page it came from.
    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, string page, Dictionary<string, string> fields)
    {
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return client.PostAsync(url, new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }

    private static string LinkTo(string page, string address)
        => Regex.Match(page, $"<a [^>]*href=\"{address}\"[^>]*>[^<]*</a>").Value;

    private static int CountIn(string page, string label)
        => ReadNumber(page, $"<th scope=\"row\" class=\"fw-normal\">{label}</th>\\s*<td class=\"text-end fw-semibold\">(\\d+)</td>");

    private static int PublicPlacesOfType(string page, string placeType)
        => ReadNumber(page, $"<th scope=\"row\" class=\"fw-normal text-break\">{placeType}</th>\\s*<td class=\"text-end\">(\\d+)</td>");

    private static int ReadNumber(string page, string pattern)
    {
        var match = Regex.Match(page, pattern);

        Assert.That(match.Success, Is.True, pattern);

        return int.Parse(match.Groups[1].Value);
    }

    private sealed class FailingDashboardService : IAdminDashboardService
    {
        public Task<AdminDashboardViewModel> GetAsync() => throw new InvalidOperationException("Thrown by the test.");
    }
}
