using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using static StudySpot.Common.LoginLimitConstants;

namespace StudySpot.Tests.Http;

[TestFixture]
[Category("Database")]
public class LoginProtectionTests
{
    private const string Email = "maria@example.test";
    private const string Password = "Test-Passw0rd";
    private const string WrongPassword = "Wrong-Passw0rd";

    private StudySpotApplication application = null!;
    private WebApplicationFactory<Program> host = null!;
    private CountingPasswordHasher hasher = null!;
    private IServiceScope scope = null!;
    private HttpClient client = null!;

    private UserManager<ApplicationUser> Users => scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

    [SetUp]
    public async Task SetUp()
    {
        application = new StudySpotApplication();
        hasher = new CountingPasswordHasher();
        host = application.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<IPasswordHasher<ApplicationUser>>(hasher)));
        scope = host.Services.CreateScope();
        client = CreateClient("10.0.0.1");

        using var registrationClient = CreateClient("10.0.0.200");
        using var response = await PostAsync(registrationClient, "/Account/Register", new()
        {
            ["Email"] = Email,
            ["Password"] = Password,
            ["ConfirmPassword"] = Password
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [TearDown]
    public void TearDown()
    {
        client.Dispose();
        scope.Dispose();
        host.Dispose();
        application.Dispose();
    }

    [Test]
    public async Task Login_WithinTheLimit_WorksAsBefore()
    {
        for (var attempt = 1; attempt < RequestsPerWindow; attempt++)
        {
            using var failed = await LoginAsync(client, "nobody@example.test", WrongPassword);

            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Attempt {attempt}");
        }

        using var response = await LoginAsync(client, Email, Password);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
    }

    [Test]
    public async Task Login_OverTheLimit_Returns429WithoutCheckingThePassword()
    {
        await UseUpTheLimitAsync(client);
        var checkedPasswords = hasher.Verifications;

        using var response = await LoginAsync(client, Email, Password);
        var page = await response.Content.ReadAsStringAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(response.Headers.RetryAfter?.Delta, Is.EqualTo(TimeSpan.FromSeconds(WindowSeconds)));
            Assert.That(page, Does.Contain("Too many attempts").And.Contain("StudySpot").And.Not.Contain(Password));
            Assert.That(response.Headers.Contains("Set-Cookie") && response.Headers.GetValues("Set-Cookie").Any(c => c.Contains("Identity.Application")), Is.False);
            Assert.That(hasher.Verifications, Is.EqualTo(checkedPasswords));
        }
    }

    [Test]
    public async Task Login_LimitOfOneAddress_DoesNotAffectAnother()
    {
        await UseUpTheLimitAsync(client);
        using var otherClient = CreateClient("10.0.0.2");

        using var limited = await LoginAsync(client, Email, Password);
        using var allowed = await LoginAsync(otherClient, Email, Password);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limited.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(allowed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }
    }

    [Test]
    public async Task OtherRequests_AreNotLimited()
    {
        using var login = await LoginAsync(client, Email, Password);
        await UseUpTheLimitAsync(client, alreadyUsed: 1);

        for (var request = 1; request <= RequestsPerWindow * 2; request++)
        {
            foreach (var url in new[] { "/", "/StudyPlaces", "/StudySessions" })
            {
                using var response = await client.GetAsync(url);

                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), url);
            }
        }

        using var logout = await PostAsync(client, "/Account/Logout", new(), tokenPage: "/");
        using var loginPage = await client.GetAsync("/Account/Login");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(loginPage.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [Test]
    public async Task SimultaneousWrongPasswords_ArePasswordCheckedOneAtATimeAndLockTheAccount()
    {
        // Every request has its own address, so only the protection of the account can stop them.
        var spellings = new[] { Email, "MARIA@EXAMPLE.TEST", " Maria@Example.test " };
        var responses = await SendTogetherAsync(8, i => (spellings[i % spellings.Length], WrongPassword));

        var user = await Users.FindByEmailAsync(Email);
        using var lateClient = CreateClient("10.0.0.3");
        using var correct = await LoginAsync(lateClient, Email, Password);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(responses, Has.All.Property(nameof(HttpResponseMessage.StatusCode)).EqualTo(HttpStatusCode.OK));
            Assert.That(hasher.MostAtOnce, Is.EqualTo(1));
            Assert.That(hasher.Verifications, Is.EqualTo(5), "Nothing is checked after the account is locked.");
            Assert.That(user!.LockoutEnd, Is.EqualTo(DateTimeOffset.UtcNow.AddMinutes(15)).Within(TimeSpan.FromMinutes(1)));
            Assert.That(correct.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
    }

    [Test]
    public async Task SimultaneousWrongPasswords_BelowTheLockout_AreAllCounted()
    {
        await SendTogetherAsync(4, _ => (Email, WrongPassword));

        var user = await Users.FindByEmailAsync(Email);

        Assert.That(user!.AccessFailedCount, Is.EqualTo(4));
    }

    [Test]
    public async Task SimultaneousCorrectLogins_AllSucceed()
    {
        var responses = await SendTogetherAsync(3, _ => (Email, Password));

        Assert.That(responses, Has.All.Property(nameof(HttpResponseMessage.StatusCode)).EqualTo(HttpStatusCode.Redirect));
    }

    [Test]
    public async Task Login_WhenTooManyAttemptsWaitForTheAccount_Returns429()
    {
        var limiter = host.Services.GetRequiredService<LoginConcurrencyLimiter>();
        var accountName = Users.NormalizeName(Email);
        var otherEmail = Enumerable.Range(1, 1000)
            .Select(i => $"user{i}@example.test")
            .First(email => limiter.GetSlot(Users.NormalizeName(email)) != limiter.GetSlot(accountName));
        var checkedPasswords = hasher.Verifications;

        // The test takes the place of an attempt that is in progress and fills the line behind it.
        using var inProgress = await limiter.AcquireAsync(accountName);
        using var cancellation = new CancellationTokenSource();
        var waiting = Enumerable.Range(0, WaitingAttemptsPerSlot)
            .Select(_ => limiter.AcquireAsync(accountName, cancellation.Token).AsTask())
            .ToList();

        using var refused = await LoginAsync(client, Email.ToUpperInvariant(), Password);
        using var otherAccount = await LoginAsync(client, otherEmail, WrongPassword);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(await refused.Content.ReadAsStringAsync(), Does.Contain("Too many attempts"));
            Assert.That(otherAccount.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(hasher.Verifications, Is.EqualTo(checkedPasswords));
        }

        await cancellation.CancelAsync();
        Assert.That(async () => await Task.WhenAll(waiting), Throws.InstanceOf<OperationCanceledException>());
    }

    private HttpClient CreateClient(string address)
    {
        var newClient = host.CreateDefaultClient(new Uri("https://localhost"), new CookieContainerHandler());
        newClient.DefaultRequestHeaders.Add(TestClientAddressFilter.Header, address);

        return newClient;
    }

    // The tokens are read first, so that the password requests really start together.
    private async Task<HttpResponseMessage[]> SendTogetherAsync(int count, Func<int, (string Email, string Password)> attempt)
    {
        var requests = new List<(HttpClient Client, Dictionary<string, string> Form)>();

        for (var i = 0; i < count; i++)
        {
            var sender = CreateClient($"10.0.1.{i + 1}");
            var (email, password) = attempt(i);
            var form = LoginForm(email, password);
            form["__RequestVerificationToken"] = await ReadTokenAsync(sender, "/Account/Login");
            requests.Add((sender, form));
        }

        return await Task.WhenAll(requests.Select(r => r.Client.PostAsync("/Account/Login", new FormUrlEncodedContent(r.Form))));
    }

    private static async Task UseUpTheLimitAsync(HttpClient sender, int alreadyUsed = 0)
    {
        for (var attempt = alreadyUsed; attempt < RequestsPerWindow; attempt++)
        {
            // Empty forms are counted like any other login request and touch no account.
            using var response = await sender.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>()));

            Assert.That(response.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));
        }
    }

    private static Dictionary<string, string> LoginForm(string email, string password)
        => new() { ["Email"] = email, ["Password"] = password };

    private static Task<HttpResponseMessage> LoginAsync(HttpClient sender, string email, string password)
        => PostAsync(sender, "/Account/Login", LoginForm(email, password));

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient sender, string url, Dictionary<string, string> fields, string? tokenPage = null)
    {
        fields["__RequestVerificationToken"] = await ReadTokenAsync(sender, tokenPage ?? url);

        return await sender.PostAsync(url, new FormUrlEncodedContent(fields));
    }

    private static async Task<string> ReadTokenAsync(HttpClient sender, string page)
    {
        var html = await sender.GetStringAsync(page);

        return Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    }

    // Records how many passwords were checked, and how many of them at the same moment.
    private sealed class CountingPasswordHasher : PasswordHasher<ApplicationUser>
    {
        private int current;
        private int mostAtOnce;
        private int verifications;

        public int MostAtOnce => mostAtOnce;

        public int Verifications => verifications;

        public override PasswordVerificationResult VerifyHashedPassword(
            ApplicationUser user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref verifications);
            var now = Interlocked.Increment(ref current);
            InterlockedMax(ref mostAtOnce, now);

            // Long enough for requests that are not held back to overlap here.
            Thread.Sleep(50);

            try
            {
                return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
            }
            finally
            {
                Interlocked.Decrement(ref current);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            var seen = target;

            while (value > seen)
            {
                seen = Interlocked.CompareExchange(ref target, value, seen);
            }
        }
    }
}
