using Microsoft.EntityFrameworkCore;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Admin;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class AdminDashboardServiceTests
{
    private static readonly DateOnly Day = new(2026, 3, 16);

    private TestDatabase database = null!;

    [SetUp]
    public void SetUp() => database = new TestDatabase();

    [TearDown]
    public void TearDown() => database.Dispose();

    [Test]
    public async Task GetAsync_WithNothingAtAll_ReturnsZeros()
    {
        using (var context = database.CreateContext())
        {
            await context.Users.ExecuteDeleteAsync();
            await context.PlaceTypes.ExecuteDeleteAsync();
        }

        var model = await GetAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.UsersCount, Is.Zero);
            Assert.That(model.PublicPlacesCount, Is.Zero);
            Assert.That(model.PrivatePlacesCount, Is.Zero);
            Assert.That(model.SessionsCount, Is.Zero);
            Assert.That(model.ReviewsCount, Is.Zero);
            Assert.That(model.ReportedReviewsCount, Is.Zero);
            Assert.That(model.FavoritesCount, Is.Zero);
            Assert.That(model.StudyGoalsCount, Is.Zero);
            Assert.That(model.PlaceTypesCount, Is.Zero);
            Assert.That(model.PlaceTypes, Is.Empty);
        }
    }

    [Test]
    public async Task GetAsync_WithoutPlaces_ListsEveryTypeByName()
    {
        var model = await GetAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.UsersCount, Is.EqualTo(2));
            Assert.That(model.PlaceTypesCount, Is.EqualTo(5));
            Assert.That(model.PlaceTypes.Select(t => t.Name), Is.EqualTo(new[] { "Cafe", "Home", "Library", "Other", "University" }));
            Assert.That(model.PlaceTypes.Select(t => t.PublicPlacesCount), Is.All.Zero);
        }
    }

    [Test]
    public async Task GetAsync_CountsTheRecordsOfEveryUserAndThoseWithoutAnOwner()
    {
        var publicOfA = database.AddPlace("Public of A", ownerId: UserA, isPublic: true);
        var privateOfA = database.AddPlace("Private of A", ownerId: UserA);
        var publicOfB = database.AddPlace("Public of B", ownerId: UserB, isPublic: true, placeTypeId: CafeTypeId);
        database.AddPlace("Private of B", ownerId: UserB);
        database.AddPlace("Public without owner", ownerId: null, isPublic: true);
        database.AddPlace("Private without owner", ownerId: null);
        database.AddSession(publicOfA.Id, Day, ownerId: UserA);
        database.AddSession(privateOfA.Id, Day, ownerId: UserA);
        database.AddSession(publicOfA.Id, Day, ownerId: UserB);
        database.AddSession(publicOfB.Id, Day, ownerId: null);
        // Sessions dated in the future exist too, although the personal statistics leave them out.
        database.AddSession(publicOfB.Id, new DateOnly(2999, 1, 1), ownerId: UserB);
        AddRecords(
            new Review { UserId = UserA, StudyPlaceId = publicOfB.Id, Rating = 5, Comment = "A quiet and bright room." },
            new Review { UserId = UserB, StudyPlaceId = publicOfA.Id, Rating = 2, Comment = "Far too loud in the evening." },
            new Favorite { UserId = UserA, StudyPlaceId = publicOfA.Id },
            new Favorite { UserId = UserA, StudyPlaceId = publicOfB.Id },
            new Favorite { UserId = UserB, StudyPlaceId = publicOfA.Id },
            new StudyGoal { UserId = UserA, WeekStartDate = Day, TargetMinutes = 300 },
            new StudyGoal { UserId = UserA, WeekStartDate = Day.AddDays(7), TargetMinutes = 300 },
            new StudyGoal { UserId = UserB, WeekStartDate = Day, TargetMinutes = 600 });

        var model = await GetAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.UsersCount, Is.EqualTo(2));
            Assert.That(model.PublicPlacesCount, Is.EqualTo(3));
            Assert.That(model.PrivatePlacesCount, Is.EqualTo(3));
            Assert.That(model.SessionsCount, Is.EqualTo(5));
            Assert.That(model.ReviewsCount, Is.EqualTo(2));
            Assert.That(model.FavoritesCount, Is.EqualTo(3));
            Assert.That(model.StudyGoalsCount, Is.EqualTo(3));
            Assert.That(CountOf(model, "Library"), Is.EqualTo(2));
            Assert.That(CountOf(model, "Cafe"), Is.EqualTo(1));
            Assert.That(CountOf(model, "University"), Is.Zero);
        }
    }

    [Test]
    public async Task GetAsync_IncludesTypesWithOnlyPrivatePlacesOrWithoutAnyPlace()
    {
        database.AddPlace("Hidden cafe", placeTypeId: CafeTypeId);
        AddRecords(new PlaceType { Name = "Attic" });

        var model = await GetAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.PlaceTypesCount, Is.EqualTo(6));
            Assert.That(model.PlaceTypes[0].Name, Is.EqualTo("Attic"));
            Assert.That(model.PlaceTypes.Select(t => t.PublicPlacesCount), Is.All.Zero);
            Assert.That(model.PublicPlacesCount, Is.Zero);
            Assert.That(model.PrivatePlacesCount, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task GetAsync_CountsTheReviewsWithReportsOnce_AndLeavesOutThoseOfPrivatePlaces()
    {
        var publicPlace = database.AddPlace("Public", ownerId: UserA, isPublic: true);
        var privatePlace = database.AddPlace("Private", ownerId: UserA, isPublic: false);
        var reviewed = new Review { StudyPlaceId = publicPlace.Id, UserId = UserB, Rating = 4, Comment = "Good place to study.", CreatedOnUtc = Day.ToDateTime(TimeOnly.MinValue) };
        var hidden = new Review { StudyPlaceId = privatePlace.Id, UserId = UserB, Rating = 2, Comment = "Odd place to study.", CreatedOnUtc = Day.ToDateTime(TimeOnly.MinValue) };
        AddRecords(reviewed, hidden);
        AddRecords(
            new ReviewReport { ReviewId = reviewed.Id, ReporterId = UserA, Reason = ReviewReportReason.Spam, CreatedOnUtc = Day.ToDateTime(TimeOnly.MinValue) },
            new ReviewReport { ReviewId = hidden.Id, ReporterId = UserA, Reason = ReviewReportReason.Spam, CreatedOnUtc = Day.ToDateTime(TimeOnly.MinValue) });

        var model = await GetAsync();

        Assert.That(model.ReportedReviewsCount, Is.EqualTo(1));
    }

    [Test]
    public async Task GetAsync_UsesTheSameQueriesForAnyAmountOfData()
    {
        var queries = new QueryCounter { IncludesIdentityTables = true };
        await GetAsync(queries);
        var queriesWithoutData = queries.Count;

        for (var number = 1; number <= 30; number++)
        {
            var place = database.AddPlace($"Place {number}", isPublic: true, placeTypeId: number % 5 + 1);
            database.AddSession(place.Id, Day);
            AddRecords(new Favorite { UserId = UserA, StudyPlaceId = place.Id });
        }

        queries.Commands.Clear();
        var model = await GetAsync(queries);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.PublicPlacesCount, Is.EqualTo(30));
            // One for the types with their public places and one for each of the other seven totals.
            Assert.That(queriesWithoutData, Is.EqualTo(8));
            Assert.That(queries.Count, Is.EqualTo(queriesWithoutData));
            Assert.That(queries.Commands, Has.All.Contain("COUNT("));
        }
    }

    [Test]
    public async Task GetAsync_LoadsNoRecords()
    {
        var place = database.AddPlace("Public", isPublic: true);
        database.AddSession(place.Id, Day);

        using var context = database.CreateContext();
        await new AdminDashboardService(context).GetAsync();

        Assert.That(context.ChangeTracker.Entries(), Is.Empty);
    }

    private static int CountOf(AdminDashboardViewModel model, string placeType)
        => model.PlaceTypes.Single(t => t.Name == placeType).PublicPlacesCount;

    private async Task<AdminDashboardViewModel> GetAsync(QueryCounter? queries = null)
    {
        using var context = queries == null ? database.CreateContext() : database.CreateContext(queries);

        return await new AdminDashboardService(context).GetAsync();
    }

    private void AddRecords(params object[] records)
    {
        using var context = database.CreateContext();
        context.AddRange(records);
        context.SaveChanges();
    }
}
