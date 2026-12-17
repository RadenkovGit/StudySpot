using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StudySpot.Data;
using StudySpot.Data.Entities;

namespace StudySpot.Tests.Infrastructure;

// Runs the application with its real configuration, but over a private in-memory SQLite database.
public sealed class StudySpotApplication : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=True");

    private static readonly Uri BaseAddress = new("https://localhost");

    // Replaces the clock of the computer for the tests that depend on the date.
    public TimeProvider? Clock { get; init; }

    // Sees the commands of the requests, for the tests that count them.
    public IInterceptor? Interceptor { get; init; }

    // A database in a file instead, for the tests that need several connections at the same time.
    public string? ConnectionString { get; init; }

    public HttpClient CreateAnonymousClient() => CreateDefaultClient(BaseAddress, new CookieContainerHandler());

    // Skips the login page for tests about something else, by issuing the cookie that a sign-in would.
    public async Task<HttpClient> CreateClientForAsync(string userName)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);

        var principal = await signIn.CreateUserPrincipalAsync((await users.FindByNameAsync(userName))!);
        var ticket = new AuthenticationTicket(principal, IdentityConstants.ApplicationScheme);

        var cookies = new CookieContainer();
        cookies.Add(BaseAddress, new Cookie(options.Cookie.Name!, options.TicketDataFormat.Protect(ticket)));

        return CreateDefaultClient(BaseAddress, new CookieContainerHandler(cookies));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        connection.Open();
        CreateSchema();

        builder.UseEnvironment("Testing");

        // The configured connection string is replaced, so the tests can never reach SQL Server.
        builder.UseSetting("ConnectionStrings:DefaultConnection", "unused");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<StudySpotDbContext>>();
            services.AddDbContext<StudySpotDbContext>(options =>
            {
                UseDatabase(options);

                if (Interceptor != null)
                {
                    options.AddInterceptors(Interceptor);
                }
            });

            // Keys stay in memory, so the tests need no write access to the key folder.
            services.AddDataProtection().UseEphemeralDataProtectionProvider();

            services.AddSingleton<IStartupFilter, TestClientAddressFilter>();

            if (Clock != null)
            {
                services.AddSingleton(Clock);
            }
        });
    }

    // The application seeds the roles while it starts, so the tables must exist before that.
    private void CreateSchema()
    {
        var options = new DbContextOptionsBuilder<StudySpotDbContext>();
        UseDatabase(options);

        using var context = new StudySpotDbContext(options.Options);
        context.Database.EnsureCreated();
    }

    private void UseDatabase(DbContextOptionsBuilder options)
    {
        if (ConnectionString == null)
        {
            options.UseSqlite(connection);
        }
        else
        {
            options.UseSqlite(ConnectionString);
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            connection.Dispose();
        }
    }
}
