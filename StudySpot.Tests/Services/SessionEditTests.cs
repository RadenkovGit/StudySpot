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
public class SessionEditTests
{
    private static readonly DateOnly OldDate = new(2026, 3, 10);
    private static readonly DateOnly NewDate = new(2026, 4, 20);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudySessionService service = null!;

    private int atrium;
    private int cellar;
    private int privateOfB;
    private int publicOfB;
    private int session;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudySessionService(context);

        atrium = database.AddPlace("Atrium").Id;
        cellar = database.AddPlace("Cellar").Id;
        privateOfB = database.AddPlace("Private of B", ownerId: UserB).Id;
        publicOfB = database.AddPlace("Public of B", ownerId: UserB, isPublic: true).Id;
        session = database.AddSession(atrium, OldDate, 60, "old notes").Id;
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [Test]
    public async Task GetForEditAsync_ReturnsTheStoredValues()
    {
        var model = await service.GetForEditAsync(session, UserA);

        Assert.That(model, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(model.Id, Is.EqualTo(session));
            Assert.That(model.StudyPlaceId, Is.EqualTo(atrium));
            Assert.That(model.Date, Is.EqualTo(OldDate));
            Assert.That(model.DurationMinutes, Is.EqualTo(60));
            Assert.That(model.Notes, Is.EqualTo("old notes"));
        }
    }

    [Test]
    public async Task GetForEditAsync_OfAnotherUsersOwnerlessOrMissingSession_ReturnsNull()
    {
        var ownerless = database.AddSession(atrium, OldDate, ownerId: null).Id;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.GetForEditAsync(session, UserB), Is.Null);
            Assert.That(await service.GetForEditAsync(ownerless, UserA), Is.Null);
            Assert.That(await service.GetForEditAsync(ownerless, null!), Is.Null);
            Assert.That(await service.GetForEditAsync(999, UserA), Is.Null);
        }
    }

    [Test]
    public async Task UpdateAsync_ChangesEveryEditableFieldAndKeepsTheOwner()
    {
        var result = await service.UpdateAsync(Changes(session, cellar), UserA);

        var stored = await StoredAsync(session);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudySessionChangeResult.Success));
            Assert.That(stored.StudyPlaceId, Is.EqualTo(cellar));
            Assert.That(stored.Date, Is.EqualTo(NewDate));
            Assert.That(stored.DurationMinutes, Is.EqualTo(90));
            Assert.That(stored.Notes, Is.EqualTo("new notes"));
            Assert.That(stored.OwnerId, Is.EqualTo(UserA));
        }
    }

    [Test]
    public async Task UpdateAsync_ToAPublicPlaceOfAnotherUser_IsAllowed()
    {
        var result = await service.UpdateAsync(Changes(session, publicOfB), UserA);

        Assert.That(result, Is.EqualTo(StudySessionChangeResult.Success));
    }

    [Test]
    public async Task UpdateAsync_ToAPlaceTheUserCannotSee_ChangesNothing()
    {
        var hidden = await service.UpdateAsync(Changes(session, privateOfB), UserA);
        var missing = await service.UpdateAsync(Changes(session, 999), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hidden, Is.EqualTo(StudySessionChangeResult.PlaceUnavailable));
            Assert.That(missing, Is.EqualTo(StudySessionChangeResult.PlaceUnavailable));
            await AssertUnchangedAsync(session, UserA);
        }
    }

    [Test]
    public async Task UpdateAsync_OfAnotherUsersSession_ChangesNothing()
    {
        var result = await service.UpdateAsync(Changes(session, publicOfB), UserB);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudySessionChangeResult.NotFound));
            await AssertUnchangedAsync(session, UserA);
        }
    }

    [Test]
    public async Task UpdateAsync_OfAnOwnerlessOrMissingSession_ReturnsNotFound()
    {
        var ownerless = database.AddSession(atrium, OldDate, 60, "old notes", ownerId: null).Id;

        var legacy = await service.UpdateAsync(Changes(ownerless, atrium), UserA);
        var missing = await service.UpdateAsync(Changes(999, atrium), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(legacy, Is.EqualTo(StudySessionChangeResult.NotFound));
            Assert.That(missing, Is.EqualTo(StudySessionChangeResult.NotFound));
            await AssertUnchangedAsync(ownerless, null);
        }
    }

    [Test]
    public async Task UpdateAsync_MovesTheMinutesFromOnePlaceToTheOther()
    {
        database.AddSession(atrium, OldDate, 15);
        database.AddSession(cellar, OldDate, 20);
        database.AddSession(cellar, OldDate, 500, ownerId: UserB);
        var places = new StudyPlaceService(context);

        await service.UpdateAsync(Changes(session, cellar), UserA);

        var from = await places.GetDetailsAsync(atrium, UserA);
        var to = await places.GetDetailsAsync(cellar, UserA);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((from!.SessionsCount, from.TotalMinutes), Is.EqualTo((1, 15)));
            Assert.That((to!.SessionsCount, to.TotalMinutes), Is.EqualTo((2, 110)));
            Assert.That((await service.GetHistoryAsync(atrium, UserA)).Select(s => s.Id), Has.No.Member(session));
            Assert.That((await service.GetHistoryAsync(cellar, UserA)).Select(s => s.Id), Has.Member(session));
        }
    }

    [Test]
    public async Task UpdateAsync_WithANewerDate_MovesTheSessionToTheTopOfTheRecentOnes()
    {
        var newer = database.AddSession(atrium, new DateOnly(2026, 4, 1)).Id;

        await service.UpdateAsync(Changes(session, atrium), UserA);
        var recent = await service.GetRecentAsync(5, UserA);

        Assert.That(recent.Select(s => s.Id), Is.EqualTo(new[] { session, newer }));
    }

    private static StudySessionEditViewModel Changes(int id, int placeId) => new()
    {
        Id = id,
        StudyPlaceId = placeId,
        Date = NewDate,
        DurationMinutes = 90,
        Notes = "new notes"
    };

    private async Task<StudySession> StoredAsync(int id)
    {
        using var verification = database.CreateContext();

        return await verification.StudySessions.SingleAsync(s => s.Id == id);
    }

    private async Task AssertUnchangedAsync(int id, string? ownerId)
    {
        var stored = await StoredAsync(id);
        Assert.That(
            (stored.StudyPlaceId, stored.Date, stored.DurationMinutes, stored.Notes, stored.OwnerId),
            Is.EqualTo((atrium, OldDate, 60, "old notes", ownerId)));
    }
}
