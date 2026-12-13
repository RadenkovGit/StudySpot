using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Identity;

[TestFixture]
[Category("Database")]
public class IdentityTests
{
    private const string Password = "Test-Passw0rd";

    private StudySpotApplication application = null!;
    private IServiceScope scope = null!;

    private UserManager<ApplicationUser> Users => Resolve<UserManager<ApplicationUser>>();

    private SignInManager<ApplicationUser> SignIn => Resolve<SignInManager<ApplicationUser>>();

    [SetUp]
    public void SetUp()
    {
        application = new StudySpotApplication();
        scope = application.Services.CreateScope();
    }

    [TearDown]
    public void TearDown()
    {
        scope.Dispose();
        application.Dispose();
    }

    [Test]
    public void IdentityServices_AreRegistered()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => Users, Throws.Nothing);
            Assert.That(() => SignIn, Throws.Nothing);
            Assert.That(() => Resolve<RoleManager<IdentityRole>>(), Throws.Nothing);
        }
    }

    [Test]
    public async Task Authentication_UsesTheApplicationCookie()
    {
        var schemes = Resolve<IAuthenticationSchemeProvider>();
        var scheme = await schemes.GetDefaultAuthenticateSchemeAsync();
        var cookie = Resolve<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scheme?.Name, Is.EqualTo(IdentityConstants.ApplicationScheme));
            Assert.That(cookie.LoginPath.Value, Is.EqualTo("/Account/Login"));
            Assert.That(cookie.AccessDeniedPath.Value, Is.EqualTo("/Account/AccessDenied"));
        }
    }

    [Test]
    public async Task CreateUser_StoresAHashAndVerifiesThePassword()
    {
        var user = await CreateUserAsync("maria@example.test");

        var saved = await Users.FindByEmailAsync("MARIA@example.test");

        Assert.That(saved, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved.Id, Is.EqualTo(user.Id));
            Assert.That(saved.PasswordHash, Is.Not.Empty.And.Not.Contains(Password));
            Assert.That(await Users.CheckPasswordAsync(saved, Password), Is.True);
            Assert.That(await Users.CheckPasswordAsync(saved, "Wrong-Passw0rd"), Is.False);
        }
    }

    [TestCase("Abcdef1", "PasswordTooShort")]
    [TestCase("abcdefg1", "PasswordRequiresUpper")]
    [TestCase("ABCDEFG1", "PasswordRequiresLower")]
    [TestCase("Abcdefgh", "PasswordRequiresDigit")]
    public async Task CreateUser_WithWeakPassword_Fails(string password, string errorCode)
    {
        var result = await Users.CreateAsync(NewUser("maria@example.test"), password);

        Assert.That(result.Errors.Select(e => e.Code), Is.EqualTo(new[] { errorCode }));
    }

    [Test]
    public async Task CreateUser_WithShortestPasswordAndNoSymbol_Succeeds()
    {
        var result = await Users.CreateAsync(NewUser("maria@example.test"), "Abcdefg1");

        Assert.That(result.Succeeded, Is.True);
    }

    [Test]
    public async Task CreateUser_WithUsedEmail_Fails()
    {
        await CreateUserAsync("maria@example.test");
        var second = new ApplicationUser { UserName = "other", Email = "Maria@Example.test" };

        var result = await Users.CreateAsync(second, Password);

        Assert.That(result.Errors.Select(e => e.Code), Is.EqualTo(new[] { "DuplicateEmail" }));
    }

    [Test]
    public async Task SignIn_WithUnconfirmedEmail_IsAllowed()
    {
        var user = await CreateUserAsync("maria@example.test");

        var result = await SignIn.CheckPasswordSignInAsync(user, Password, lockoutOnFailure: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(user.EmailConfirmed, Is.False);
            Assert.That(result.Succeeded, Is.True);
        }
    }

    [Test]
    public async Task SignIn_AfterFiveWrongPasswords_LocksTheAccount()
    {
        var user = await CreateUserAsync("maria@example.test");

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var failed = await SignIn.CheckPasswordSignInAsync(user, "Wrong-Passw0rd", lockoutOnFailure: true);

            Assert.That(failed.IsLockedOut, Is.False, $"Attempt {attempt}");
        }

        var fifth = await SignIn.CheckPasswordSignInAsync(user, "Wrong-Passw0rd", lockoutOnFailure: true);
        var correct = await SignIn.CheckPasswordSignInAsync(user, Password, lockoutOnFailure: true);
        var lockoutEnd = await Users.GetLockoutEndDateAsync(user);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fifth.IsLockedOut, Is.True);
            Assert.That(correct.IsLockedOut, Is.True);
            Assert.That(lockoutEnd, Is.EqualTo(DateTimeOffset.UtcNow.AddMinutes(15)).Within(TimeSpan.FromMinutes(1)));
        }
    }

    [TestCase("/")]
    [TestCase("/StudyPlaces")]
    [TestCase("/StudyPlaces/Create")]
    [TestCase("/StudySessions")]
    public async Task ExistingPages_StayOpenToAnonymousVisitors(string url)
    {
        using var client = application.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        using var response = await client.GetAsync(url);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private T Resolve<T>() where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    private static ApplicationUser NewUser(string email) => new() { UserName = email, Email = email };

    private async Task<ApplicationUser> CreateUserAsync(string email)
    {
        var user = NewUser(email);
        var result = await Users.CreateAsync(user, Password);

        Assert.That(result.Succeeded, Is.True);

        return user;
    }
}
