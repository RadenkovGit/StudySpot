using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudySessions;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class SessionOwnershipTests
{
    private static readonly DateOnly SessionDate = new(2026, 3, 10);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudySessionService service = null!;

    private StudyPlace publicPlaceOfA = null!;
    private StudyPlace privatePlaceOfA = null!;
    private StudyPlace privatePlaceOfB = null!;
    private StudyPlace legacyPlace = null!;
    private StudySession sessionOfA = null!;
    private StudySession sessionOfB = null!;
    private StudySession legacySession = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudySessionService(context);

        publicPlaceOfA = database.AddPlace("A public", isPublic: true);
        privatePlaceOfA = database.AddPlace("A private");
        privatePlaceOfB = database.AddPlace("B private", ownerId: UserB);
        legacyPlace = database.AddPlace("Legacy", ownerId: null);

        sessionOfA = database.AddSession(publicPlaceOfA.Id, SessionDate);
        sessionOfB = database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: UserB);
        legacySession = database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: null);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task HistoryAndRecentSessions_ContainOnlyTheSessionsOfTheUser()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(await service.GetHistoryAsync(null, UserA)), Is.EqualTo(new[] { sessionOfA.Id }));
            Assert.That(Ids(await service.GetHistoryAsync(publicPlaceOfA.Id, UserB)), Is.EqualTo(new[] { sessionOfB.Id }));
            Assert.That(Ids(await service.GetRecentAsync(5, UserA)), Is.EqualTo(new[] { sessionOfA.Id }));
            Assert.That(Ids(await service.GetRecentAsync(5, UserB)), Is.EqualTo(new[] { sessionOfB.Id }));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public async Task WithoutUser_NoSessionIsFound(string? userId)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.GetHistoryAsync(null, userId!), Is.Empty);
            Assert.That(await service.GetRecentAsync(5, userId!), Is.Empty);
            Assert.That(await service.GetAsync(legacySession.Id, userId!), Is.Null);
            Assert.That(await service.DeleteAsync(legacySession.Id, userId!), Is.False);
            Assert.That(await context.StudySessions.CountAsync(), Is.EqualTo(3));
        }
    }

    [Test]
    public async Task SessionsOfOthers_CannotBeReadOrDeleted()
    {
        foreach (var id in new[] { sessionOfB.Id, legacySession.Id })
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(await service.GetAsync(id, UserA), Is.Null);
                Assert.That(await service.DeleteAsync(id, UserA), Is.False);
            }
        }

        Assert.That(await context.StudySessions.CountAsync(), Is.EqualTo(3));
    }

    [TestCase(UserA, new[] { "A private", "A public" })]
    [TestCase(UserB, new[] { "A public", "B private" })]
    public async Task GetPlaceOptionsAsync_ReturnsPublicAndOwnPlaces(string userId, string[] expected)
    {
        var options = await service.GetPlaceOptionsAsync(userId);

        Assert.That(options.Select(o => o.Name), Is.EqualTo(expected));
    }

    [Test]
    public async Task PlaceNameAndExistence_FollowTheVisibilityOfThePlace()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.PlaceExistsAsync(publicPlaceOfA.Id, UserB), Is.True);
            Assert.That(await service.GetPlaceNameAsync(publicPlaceOfA.Id, UserB), Is.EqualTo("A public"));

            foreach (var hidden in new[] { privatePlaceOfA, legacyPlace })
            {
                Assert.That(await service.PlaceExistsAsync(hidden.Id, UserB), Is.False);
                Assert.That(await service.GetPlaceNameAsync(hidden.Id, UserB), Is.Null);
            }
        }
    }

    [Test]
    public async Task CreateAsync_AtAPublicPlaceOfAnotherUser_BelongsToTheCurrentUser()
    {
        var created = await service.CreateAsync(Form(publicPlaceOfA.Id), UserB);

        var newest = await context.StudySessions.OrderByDescending(s => s.Id).FirstAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(created, Is.True);
            Assert.That(newest.OwnerId, Is.EqualTo(UserB));
        }
    }

    [Test]
    public async Task CreateAsync_AtAnInvisiblePlace_SavesNothing()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.CreateAsync(Form(privatePlaceOfB.Id), UserA), Is.False);
            Assert.That(await service.CreateAsync(Form(legacyPlace.Id), UserA), Is.False);
            Assert.That(await context.StudySessions.CountAsync(), Is.EqualTo(3));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void CreateAsync_WithoutUser_IsRejected(string? userId)
    {
        Assert.That(
            async () => await service.CreateAsync(Form(publicPlaceOfA.Id), userId!),
            Throws.InstanceOf<ArgumentException>());
    }

    private static StudySessionFormViewModel Form(int placeId)
        => new() { StudyPlaceId = placeId, Date = SessionDate, DurationMinutes = 60 };

    private static IEnumerable<int> Ids(IEnumerable<StudySessionListItemViewModel> sessions) => sessions.Select(s => s.Id);
}
