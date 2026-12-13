using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StudySpot.Data;

namespace StudySpot.Tests.Infrastructure;

// Runs the application with its real configuration, but over a private in-memory SQLite database.
public sealed class StudySpotApplication : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("Data Source=:memory:;Foreign Keys=True");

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
            services.AddDbContext<StudySpotDbContext>(options => options.UseSqlite(connection));

            // Keys stay in memory, so the tests need no write access to the key folder.
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
        });
    }

    // The application seeds the roles while it starts, so the tables must exist before that.
    private void CreateSchema()
    {
        var options = new DbContextOptionsBuilder<StudySpotDbContext>()
            .UseSqlite(connection)
            .Options;

        using var context = new StudySpotDbContext(options);
        context.Database.EnsureCreated();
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
