using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using StudySpot.Commands;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

// The administrator comes from the command here, and everything else goes through the real pages.
[TestFixture]
[Category("Database")]
public class AdministratorProvisioningTests
{
    private const string Admin = "admin@example.test";
    private const string Member = "member@example.test";
    private const string Password = "Test-Passw0rd";

    private StudySpotApplication application = null!;
    private HttpClient client = null!;

    [SetUp]
    public void SetUp()
    {
        application = new StudySpotApplication();
        client = application.CreateAnonymousClient();
    }

    [TearDown]
    public void TearDown()
    {
        client.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task ANormalStart_CreatesNoAccountAndNoAdministrator()
    {
        await client.GetStringAsync("/");
        await client.GetStringAsync("/Account/Register");
        using var admin = await client.GetAsync("/Admin");

        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await context.Users.CountAsync(), Is.Zero);
            Assert.That(await context.UserRoles.CountAsync(), Is.Zero);
            Assert.That(await context.Roles.CountAsync(), Is.EqualTo(2));
        }
    }

    [Test]
    public async Task TheNewAdministrator_SignsInAndOpensTheDashboard()
    {
        await CreateAdministratorAsync();

        using var login = await PostAsync("/Account/Login", new() { ["Email"] = Admin, ["Password"] = Password });
        using var dashboard = await client.GetAsync("/Admin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await dashboard.Content.ReadAsStringAsync(), Does.Contain("Registered users"));
        }
    }

    [Test]
    public async Task RegisteringAfterwards_StillGivesTheUserRoleOnly()
    {
        await CreateAdministratorAsync();

        using var register = await PostAsync("/Account/Register", new()
        {
            ["Email"] = Member,
            ["Password"] = Password,
            ["ConfirmPassword"] = Password,
            ["Role"] = RoleConstants.Administrator
        });
        using var dashboard = await client.GetAsync("/Admin");
        using var denied = await client.GetAsync(dashboard.Headers.Location);

        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var member = await users.FindByNameAsync(Member);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await users.GetRolesAsync(member!), Is.EqualTo(new[] { RoleConstants.User }));
            Assert.That(dashboard.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"));
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
    }

    [Test]
    public async Task TheNewAdministrator_CannotOpenThePrivatePlaceOfAnotherUser()
    {
        await CreateAdministratorAsync();
        int placeId;

        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var owner = new ApplicationUser { UserName = Member, Email = Member };
            await users.CreateAsync(owner);

            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            var place = new StudyPlace { Name = "Secret attic", Location = "Top floor", PlaceTypeId = 1, OwnerId = owner.Id };
            context.StudyPlaces.Add(place);
            await context.SaveChangesAsync();
            placeId = place.Id;
        }

        using var login = await PostAsync("/Account/Login", new() { ["Email"] = Admin, ["Password"] = Password });
        using var details = await client.GetAsync($"/StudyPlaces/Details/{placeId}");

        Assert.That(details.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private async Task CreateAdministratorAsync()
    {
        var exitCode = await CreateAdminCommand.RunAsync(
            application.Services,
            new HostingEnvironment { EnvironmentName = "Development" },
            new FakeTerminal(Admin, Password, Password));

        Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.Created));
    }

    // Sends the form with the anti-forgery token of its own page.
    private async Task<HttpResponseMessage> PostAsync(string url, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(url);
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(url, new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }
}
