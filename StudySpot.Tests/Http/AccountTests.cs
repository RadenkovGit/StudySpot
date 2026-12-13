using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Common;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Http;

// Every account here is created and signed in through the real pages.
[TestFixture]
[Category("Database")]
public class AccountTests
{
    private const string Email = "maria@example.test";
    private const string Password = "Test-Passw0rd";
    private const string WrongPassword = "Wrong-Passw0rd";
    private const string AuthenticationCookie = ".AspNetCore.Identity.Application=";
    private const string LoginFailed = "Sign-in failed. Check your email and password.";

    private StudySpotApplication application = null!;
    private HttpClient client = null!;
    private IServiceScope scope = null!;

    private UserManager<ApplicationUser> Users => scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

    [SetUp]
    public void SetUp()
    {
        application = new StudySpotApplication();
        client = application.CreateAnonymousClient();
        scope = application.Services.CreateScope();
    }

    [TearDown]
    public void TearDown()
    {
        scope.Dispose();
        client.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task RegisterPage_HasAProtectedFormWithClientValidation()
    {
        var page = await client.GetStringAsync("/Account/Register");

        Assert.That(page, Does.Contain("__RequestVerificationToken")
            .And.Contain("type=\"email\"")
            .And.Contain("autocomplete=\"new-password\"")
            .And.Contain("data-val-length-min=\"8\"")
            .And.Contain("data-val-regex-pattern")
            .And.Contain("data-val-equalto-other")
            .And.Contain("jquery.validate.unobtrusive"));
    }

    [Test]
    public async Task LoginPage_HasAProtectedForm()
    {
        var page = await client.GetStringAsync("/Account/Login");

        Assert.That(page, Does.Contain("__RequestVerificationToken")
            .And.Contain("autocomplete=\"username\"")
            .And.Contain("autocomplete=\"current-password\"")
            .And.Contain("Remember me"));
    }

    [Test]
    public async Task Register_CreatesAUserInTheUserRoleAndSignsThemIn()
    {
        using var response = await RegisterAsync(client, Email);

        // Read first: the message is shown on the next page only.
        var home = await client.GetStringAsync(response.Headers.Location);
        var user = await Users.FindByEmailAsync(Email);

        Assert.That(user, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/"));
            Assert.That(user.UserName, Is.EqualTo(Email));
            Assert.That(user.PasswordHash, Is.Not.Empty.And.Not.Contains(Password));
            Assert.That(await Users.GetRolesAsync(user), Is.EqualTo(new[] { RoleConstants.User }));
            Assert.That(await IsSignedInAsync(client), Is.True);
            Assert.That(home, Does.Contain("Your account was created."));
        }
    }

    [Test]
    public async Task Register_TrimsTheEmailButNotThePassword()
    {
        using var response = await RegisterAsync(client, $"  {Email}  ", $" {Password} ");

        var user = await Users.FindByNameAsync(Email);

        Assert.That(user, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(user.Email, Is.EqualTo(Email));
            Assert.That(await Users.CheckPasswordAsync(user, $" {Password} "), Is.True);
            Assert.That(await Users.CheckPasswordAsync(user, Password), Is.False);
        }
    }

    [Test]
    public async Task Register_AcceptsOtherCharactersOfAnEmailAddress()
    {
        using var response = await RegisterAsync(client, "o'brien#study@example.test");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(await CountUsersAsync(), Is.EqualTo(1));
        }
    }

    [TestCase("", "The Email field is required.")]
    [TestCase("not-an-email", "The Email field is not a valid e-mail address.")]
    [TestCase("two words@example.test", "This email address cannot be used.")]
    public async Task Register_WithInvalidEmail_ShowsAMessage(string email, string message)
    {
        using var response = await RegisterAsync(client, email);

        await AssertNotRegisteredAsync(response, message);
    }

    [TestCase("Abcdef1", "minimum length of 8")]
    [TestCase("abcdefg1", "The password needs an uppercase letter")]
    [TestCase("ABCDEFG1", "The password needs an uppercase letter")]
    [TestCase("Abcdefgh", "The password needs an uppercase letter")]
    public async Task Register_WithWeakPassword_ShowsAMessage(string password, string message)
    {
        using var response = await RegisterAsync(client, Email, password);

        await AssertNotRegisteredAsync(response, message);
    }

    [Test]
    public async Task Register_WithDifferentPasswords_ShowsAMessage()
    {
        using var response = await PostAsync(client, "/Account/Register", new()
        {
            ["Email"] = Email,
            ["Password"] = Password,
            ["ConfirmPassword"] = WrongPassword
        });

        await AssertNotRegisteredAsync(response, "The passwords do not match.");
    }

    [Test]
    public async Task Register_WithUsedEmail_ShowsAMessage()
    {
        await CreateAccountAsync(Email);

        using var response = await RegisterAsync(client, "MARIA@example.test");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("An account with this email address already exists."));
            Assert.That(await CountUsersAsync(), Is.EqualTo(1));
            Assert.That(await IsSignedInAsync(client), Is.False);
        }
    }

    [Test]
    public async Task Register_IgnoresSubmittedRolesAndIdentityValues()
    {
        using var response = await PostAsync(client, "/Account/Register", new()
        {
            ["Email"] = Email,
            ["Password"] = Password,
            ["ConfirmPassword"] = Password,
            ["Role"] = RoleConstants.Administrator,
            ["Roles"] = RoleConstants.Administrator,
            ["IsAdmin"] = "true",
            ["IsAdministrator"] = "true",
            ["Id"] = "chosen-id",
            ["UserId"] = "chosen-id",
            ["UserName"] = "admin",
            ["EmailConfirmed"] = "true",
            ["LockoutEnabled"] = "false"
        });

        var user = await Users.Users.SingleAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(user.Id, Is.Not.EqualTo("chosen-id"));
            Assert.That(user.UserName, Is.EqualTo(Email));
            Assert.That(user.EmailConfirmed, Is.False);
            Assert.That(user.LockoutEnabled, Is.True);
            Assert.That(await Users.GetRolesAsync(user), Is.EqualTo(new[] { RoleConstants.User }));
        }
    }

    [Test]
    public async Task Register_WhenTheRoleIsMissing_LeavesNoAccount()
    {
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.DeleteAsync((await roles.FindByNameAsync(RoleConstants.User))!);

        using var response = await RegisterAsync(client, Email);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("InvalidOperationException"));
            Assert.That(await CountUsersAsync(), Is.Zero);
            Assert.That(response.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith(AuthenticationCookie)), Is.False);
        }
    }

    [Test]
    public async Task Register_WhenTheRoleAssignmentFails_LeavesNoAccount()
    {
        using var host = WithServices(s => s.AddScoped<IUserValidator<ApplicationUser>, RejectSavedUserValidator>());
        using var hostClient = CreateClient(host);

        using var response = await RegisterAsync(hostClient, Email);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Your account could not be created."));
            Assert.That(await CountUsersAsync(), Is.Zero);
            Assert.That(await IsSignedInAsync(hostClient), Is.False);
        }
    }

    // The exception stands for the unique index rejecting a second request that passed the duplicate check.
    [TestCase(true, HttpStatusCode.OK)]
    [TestCase(false, HttpStatusCode.InternalServerError)]
    public async Task Register_WhenSavingFails_ReportsADuplicateOnlyIfTheAccountExists(bool exists, HttpStatusCode status)
    {
        if (exists)
        {
            await CreateAccountAsync(Email);
        }

        using var host = WithServices(s => s.AddScoped<IUserValidator<ApplicationUser>, FailingSaveValidator>());
        using var hostClient = CreateClient(host);

        using var response = await RegisterAsync(hostClient, Email);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(status));
            Assert.That(await response.Content.ReadAsStringAsync(), exists
                ? Does.Contain("An account with this email address already exists.")
                : Does.Not.Contain("DbUpdateException"));
            Assert.That(await CountUsersAsync(), Is.EqualTo(exists ? 1 : 0));
        }
    }

    [Test]
    public async Task Login_WithCorrectPassword_SignsIn()
    {
        await CreateAccountAsync(Email);

        using var response = await LoginAsync(client, " MARIA@example.test ", Password);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/"));
            Assert.That(await IsSignedInAsync(client), Is.True);
        }
    }

    [TestCase(Email)]
    [TestCase("nobody@example.test")]
    public async Task Login_WithWrongCredentials_ShowsTheSameMessage(string email)
    {
        await CreateAccountAsync(Email);

        using var response = await LoginAsync(client, email, WrongPassword);
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page, Does.Contain(LoginFailed).And.Not.Contain(WrongPassword));
            Assert.That(await IsSignedInAsync(client), Is.False);
        }
    }

    [Test]
    public async Task Login_AfterFiveWrongPasswords_RejectsTheCorrectOne()
    {
        await CreateAccountAsync(Email);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await LoginAsync(client, Email, WrongPassword);
        }

        using var response = await LoginAsync(client, Email, Password);
        var user = await Users.FindByNameAsync(Email);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(LoginFailed));
            Assert.That(await IsSignedInAsync(client), Is.False);
            Assert.That(user!.LockoutEnd, Is.EqualTo(DateTimeOffset.UtcNow.AddMinutes(15)).Within(TimeSpan.FromMinutes(1)));
        }
    }

    [Test]
    public async Task Login_AfterFourWrongPasswords_StillWorksAndResetsTheCount()
    {
        await CreateAccountAsync(Email);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using var failed = await LoginAsync(client, Email, WrongPassword);
        }

        using var response = await LoginAsync(client, Email, Password);
        var user = await Users.FindByNameAsync(Email);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(user!.AccessFailedCount, Is.Zero);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Login_KeepsTheCookieOnlyWhenAskedTo(bool rememberMe)
    {
        await CreateAccountAsync(Email);

        using var response = await LoginAsync(client, Email, Password, rememberMe);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(AuthenticationCookie));

        Assert.That(cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase), Is.EqualTo(rememberMe));
    }

    [Test]
    public async Task Login_ReturnsToTheProtectedPageThatWasRequested()
    {
        await CreateAccountAsync(Email);

        using var challenge = await client.GetAsync("/StudySessions/Create?placeId=1");
        var page = await client.GetStringAsync(challenge.Headers.Location);
        var action = WebUtility.HtmlDecode(Regex.Match(page, "<form[^>]*action=\"(/Account/Login[^\"]*)\"").Groups[1].Value);
        using var response = await PostAsync(client, action, LoginForm(Email, Password), tokenPage: action);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/StudySessions/Create?placeId=1"));
            Assert.That(await client.GetStringAsync(response.Headers.Location), Does.Contain("City Library Reading Room"));
        }
    }

    [TestCase("https://evil.example")]
    [TestCase("//evil.example")]
    [TestCase("/\\evil.example")]
    [TestCase("javascript:alert(1)")]
    [TestCase("evil.example")]
    [TestCase("/Account/Logout")]
    public async Task Login_WithUnsafeReturnUrl_GoesHome(string returnUrl)
    {
        await CreateAccountAsync(Email);

        using var response = await PostAsync(
            client,
            $"/Account/Login?returnUrl={Uri.EscapeDataString(returnUrl)}",
            LoginForm(Email, Password),
            tokenPage: "/Account/Login");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/"));
            Assert.That(await IsSignedInAsync(client), Is.True);
        }
    }

    [Test]
    public async Task SignedInUser_CannotRegisterOrSignInAsSomeoneElse()
    {
        await CreateAccountAsync("boris@example.test");
        await CreateAccountAsync(Email);
        using var login = await LoginAsync(client, Email, Password);

        using var registerPage = await client.GetAsync("/Account/Register");
        using var loginPage = await client.GetAsync("/Account/Login?returnUrl=%2FAccount%2FLogin");
        using var register = await PostAsync(client, "/Account/Register", RegisterForm("new@example.test", Password), tokenPage: "/");
        using var secondLogin = await PostAsync(client, "/Account/Login", LoginForm("boris@example.test", Password), tokenPage: "/");

        using (Assert.EnterMultipleScope())
        {
            foreach (var response in new[] { registerPage, loginPage, register, secondLogin })
            {
                Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/"));
            }

            Assert.That(await CountUsersAsync(), Is.EqualTo(2));
            Assert.That(await client.GetStringAsync("/"), Does.Contain(Email).And.Not.Contain("boris@example.test"));
        }
    }

    [Test]
    public async Task Logout_SignsOutAndGoesHome()
    {
        using var register = await RegisterAsync(client, Email);

        using var response = await PostAsync(client, "/Account/Logout", new(), tokenPage: "/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/"));
            Assert.That(await IsSignedInAsync(client), Is.False);
        }
    }

    [Test]
    public async Task Logout_ByGet_DoesNothing()
    {
        using var register = await RegisterAsync(client, Email);

        using var response = await client.GetAsync("/Account/Logout");

        using (Assert.EnterMultipleScope())
        {
            // The test host answers 404 and the published application 405; neither runs the action.
            Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed));
            Assert.That(await IsSignedInAsync(client), Is.True);
        }
    }

    [Test]
    public async Task Logout_WithoutAntiforgeryToken_DoesNothing()
    {
        using var register = await RegisterAsync(client, Email);

        using var response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>()));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await IsSignedInAsync(client), Is.True);
        }
    }

    [Test]
    public async Task Logout_WhenAnonymous_AsksToSignIn()
    {
        using var response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/Login"));
    }

    [Test]
    public async Task AccountForms_WithoutAntiforgeryToken_AreRejected()
    {
        await CreateAccountAsync(Email);

        using var register = await client.PostAsync("/Account/Register", new FormUrlEncodedContent(RegisterForm("new@example.test", Password)));
        using var login = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(LoginForm(Email, Password)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(register.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await CountUsersAsync(), Is.EqualTo(1));
            Assert.That(await IsSignedInAsync(client), Is.False);
        }
    }

    [Test]
    public async Task Navigation_DependsOnWhetherTheUserIsSignedIn()
    {
        var anonymous = await client.GetStringAsync("/");
        using var register = await RegisterAsync(client, Email);
        var signedIn = await client.GetStringAsync("/");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(anonymous, Does.Contain("/Account/Register").And.Contain("/Account/Login")
                .And.Not.Contain("/Account/Logout").And.Not.Contain("/StudySessions"));
            Assert.That(signedIn, Does.Contain("/Account/Logout").And.Contain(Email).And.Contain("/StudySessions")
                .And.Not.Contain("/Account/Register").And.Not.Contain("/Account/Login"));
        }
    }

    [Test]
    public async Task AccessDeniedPage_HasStatus403()
    {
        using var response = await client.GetAsync("/Account/AccessDenied");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Access denied"));
        }
    }

    [Test]
    public async Task UserWithoutTheRole_IsSentToTheAccessDeniedPage()
    {
        using var host = WithServices(s => s.AddControllers().AddApplicationPart(typeof(AdministratorOnlyController).Assembly));
        using var hostClient = CreateClient(host);
        using var register = await RegisterAsync(hostClient, Email);

        using var response = await hostClient.GetAsync("/AdministratorOnly");
        using var target = await hostClient.GetAsync(response.Headers.Location);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Headers.Location?.AbsolutePath, Is.EqualTo("/Account/AccessDenied"));
            Assert.That(target.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
    }

    [Test]
    public async Task RegisteredUsers_KeepTheirPrivateDataAcrossSignIns()
    {
        using var clientB = application.CreateAnonymousClient();
        using var registerA = await RegisterAsync(client, Email);
        using var registerB = await RegisterAsync(clientB, "boris@example.test");

        var privateUrl = await CreatePlaceAsync(client, "Attic of Maria", isPublic: false);
        var publicUrl = await CreatePlaceAsync(client, "Hall of Maria", isPublic: true);
        await RecordSessionAsync(client, publicUrl, 111);
        await RecordSessionAsync(clientB, publicUrl, 222);
        using var logout = await PostAsync(client, "/Account/Logout", new(), tokenPage: "/");
        using var login = await LoginAsync(client, Email, Password);

        var historyOfA = await client.GetStringAsync("/StudySessions");
        var historyOfB = await clientB.GetStringAsync("/StudySessions");
        using var privateForB = await clientB.GetAsync(privateUrl);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(historyOfA, Does.Contain("111 min").And.Not.Contain("222 min"));
            Assert.That(historyOfB, Does.Contain("222 min").And.Not.Contain("111 min"));
            Assert.That(privateForB.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
    }

    private static Dictionary<string, string> RegisterForm(string email, string password)
        => new() { ["Email"] = email, ["Password"] = password, ["ConfirmPassword"] = password };

    private static Dictionary<string, string> LoginForm(string email, string password, bool rememberMe = false)
        => new() { ["Email"] = email, ["Password"] = password, ["RememberMe"] = rememberMe ? "true" : "false" };

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string password = Password)
        => PostAsync(client, "/Account/Register", RegisterForm(email, password));

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password, bool rememberMe = false)
        => PostAsync(client, "/Account/Login", LoginForm(email, password, rememberMe));

    private async Task CreateAccountAsync(string email)
    {
        using var otherClient = application.CreateAnonymousClient();
        using var response = await RegisterAsync(otherClient, email);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    // Reads the anti-forgery token from a real page, as a browser would.
    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, string url, Dictionary<string, string> fields, string? tokenPage = null)
    {
        var page = await client.GetStringAsync(tokenPage ?? url);
        var token = Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        return await client.PostAsync(url, new FormUrlEncodedContent(fields.Append(new("__RequestVerificationToken", token))));
    }

    private static async Task<string> CreatePlaceAsync(HttpClient client, string name, bool isPublic)
    {
        using var response = await PostAsync(client, "/StudyPlaces/Create", new()
        {
            ["Name"] = name,
            ["Location"] = "Main Street 1",
            ["PlaceTypeId"] = "1",
            ["IsPublic"] = isPublic ? "true" : "false"
        });

        return response.Headers.Location!.OriginalString;
    }

    private static async Task RecordSessionAsync(HttpClient client, string placeUrl, int minutes)
    {
        using var response = await PostAsync(client, "/StudySessions/Create", new()
        {
            ["StudyPlaceId"] = placeUrl.Split('/')[^1],
            ["Date"] = "2026-03-10",
            ["DurationMinutes"] = minutes.ToString()
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    private static async Task<bool> IsSignedInAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/StudySessions");

        return response.StatusCode == HttpStatusCode.OK;
    }

    private async Task<int> CountUsersAsync() => await Users.Users.CountAsync();

    private async Task AssertNotRegisteredAsync(HttpResponseMessage response, string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(message));
            Assert.That(await CountUsersAsync(), Is.Zero);
            Assert.That(await IsSignedInAsync(client), Is.False);
        }
    }

    private WebApplicationFactory<Program> WithServices(Action<IServiceCollection> configure)
        => application.WithWebHostBuilder(builder => builder.ConfigureTestServices(configure));

    private static HttpClient CreateClient(WebApplicationFactory<Program> host)
        => host.CreateDefaultClient(new Uri("https://localhost"), new CookieContainerHandler());

    // Accepts a new user and rejects the next change to it, which is the role assignment.
    private sealed class RejectSavedUserValidator : IUserValidator<ApplicationUser>
    {
        public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
            => await manager.FindByIdAsync(user.Id) == null
                ? IdentityResult.Success
                : IdentityResult.Failed(new IdentityError { Code = "Rejected", Description = "Rejected by the test." });
    }

    private sealed class FailingSaveValidator : IUserValidator<ApplicationUser>
    {
        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
            => throw new DbUpdateException("Thrown by the test.");
    }
}
