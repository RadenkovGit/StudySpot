using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;

namespace StudySpot.Tests.Infrastructure;

// A private in-memory SQLite database. It has real tables, foreign keys and check constraints,
// but it is not SQL Server: text comparison and column lengths behave differently.
public sealed class TestDatabase : IDisposable
{
    public const int LibraryTypeId = 1;
    public const int CafeTypeId = 2;

    private readonly SqliteConnection connection;
    private readonly DbContextOptions<StudySpotDbContext> options;

    public TestDatabase()
    {
        connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        connection.Open();

        options = new DbContextOptionsBuilder<StudySpotDbContext>()
            .UseSqlite(connection)
            .Options;

        using var context = CreateContext();
        context.Database.EnsureCreated();

        // The seeded place types stay as reference data. Each test adds the places it needs.
        context.StudyPlaces.ExecuteDelete();
    }

    public StudySpotDbContext CreateContext() => new(options);

    public StudyPlace AddPlace(
        string name,
        string location = "Main Street 1",
        int placeTypeId = LibraryTypeId,
        string? notes = null,
        bool hasWifi = false,
        bool hasPowerOutlets = false,
        int id = 0)
    {
        var place = new StudyPlace
        {
            Id = id,
            Name = name,
            Location = location,
            PlaceTypeId = placeTypeId,
            Notes = notes,
            HasWifi = hasWifi,
            HasPowerOutlets = hasPowerOutlets
        };

        using var context = CreateContext();
        context.StudyPlaces.Add(place);
        context.SaveChanges();

        return place;
    }

    public StudySession AddSession(
        int placeId,
        DateOnly date,
        int durationMinutes = 60,
        string? notes = null,
        int id = 0)
    {
        var session = new StudySession
        {
            Id = id,
            StudyPlaceId = placeId,
            Date = date,
            DurationMinutes = durationMinutes,
            Notes = notes
        };

        using var context = CreateContext();
        context.StudySessions.Add(session);
        context.SaveChanges();

        return session;
    }

    public void Dispose() => connection.Dispose();
}
