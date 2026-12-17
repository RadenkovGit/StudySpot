using Microsoft.EntityFrameworkCore;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class PlaceOwnershipTests
{
    private static readonly DateOnly SessionDate = new(2026, 3, 10);

    private TestDatabase database = null!;
    private StudySpotDbContext context = null!;
    private StudyPlaceService service = null!;

    private StudyPlace publicPlaceOfA = null!;
    private StudyPlace privatePlaceOfA = null!;
    private StudyPlace sample = null!;
    private StudyPlace legacy = null!;

    [SetUp]
    public void SetUp()
    {
        database = new TestDatabase();
        context = database.CreateContext();
        service = new StudyPlaceService(context);

        publicPlaceOfA = database.AddPlace("A public", isPublic: true);
        privatePlaceOfA = database.AddPlace("A private");
        database.AddPlace("B private", ownerId: UserB);
        sample = database.AddPlace("Sample", ownerId: null, isPublic: true);
        legacy = database.AddPlace("Legacy", ownerId: null);
    }

    [TearDown]
    public void TearDown()
    {
        context.Dispose();
        database.Dispose();
    }

    [TestCase(null, new[] { "A public", "Sample" })]
    [TestCase(UserA, new[] { "A private", "A public", "Sample" })]
    [TestCase(UserB, new[] { "A public", "B private", "Sample" })]
    public async Task GetAllAsync_ReturnsPublicAndOwnPlaces(string? userId, string[] expected)
    {
        var places = await service.GetAllAsync(null, null, userId);

        Assert.That(places.Select(p => p.Name), Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase(UserB)]
    public async Task GetAllAsync_WithSearchAndType_StillHidesPrivatePlaces(string? userId)
    {
        var bySearch = await service.GetAllAsync("A private", null, userId);
        var byType = await service.GetAllAsync(null, LibraryTypeId, userId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bySearch, Is.Empty);
            Assert.That(byType.Select(p => p.Id), Has.None.EqualTo(privatePlaceOfA.Id).And.None.EqualTo(legacy.Id));
        }
    }

    [Test]
    public async Task GetDetailsAsync_FollowsTheVisibilityOfThePlace()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await service.GetDetailsAsync(publicPlaceOfA.Id, null), Is.Not.Null);
            Assert.That(await service.GetDetailsAsync(publicPlaceOfA.Id, UserB), Is.Not.Null);
            Assert.That(await service.GetDetailsAsync(privatePlaceOfA.Id, UserA), Is.Not.Null);
            Assert.That(await service.GetDetailsAsync(privatePlaceOfA.Id, UserB), Is.Null);
            Assert.That(await service.GetDetailsAsync(privatePlaceOfA.Id, null), Is.Null);
        }
    }

    [TestCase(null, false)]
    [TestCase(UserA, true)]
    [TestCase(UserB, false)]
    public async Task GetDetailsAsync_TellsWhetherTheUserIsTheOwner(string? userId, bool expected)
    {
        var details = await service.GetDetailsAsync(publicPlaceOfA.Id, userId);

        Assert.That(details?.IsOwner, Is.EqualTo(expected));
    }

    [TestCase(null, 0, 0)]
    [TestCase(UserA, 2, 75)]
    [TestCase(UserB, 1, 200)]
    public async Task GetDetailsAsync_CountsOnlyTheSessionsOfTheUser(string? userId, int count, int minutes)
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate, 30);
        database.AddSession(publicPlaceOfA.Id, SessionDate, 45);
        database.AddSession(publicPlaceOfA.Id, SessionDate, 200, ownerId: UserB);
        database.AddSession(publicPlaceOfA.Id, SessionDate, 600, ownerId: null);

        var details = await service.GetDetailsAsync(publicPlaceOfA.Id, userId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(details?.SessionsCount, Is.EqualTo(count));
            Assert.That(details?.TotalMinutes, Is.EqualTo(minutes));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(UserA)]
    public async Task LegacyPlace_IsHiddenAndLockedForEveryone(string? userId)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await service.GetAllAsync("Legacy", null, userId)), Is.Empty);
            Assert.That(await service.GetDetailsAsync(legacy.Id, userId), Is.Null);
            Assert.That(await service.IsOwnerAsync(legacy.Id, userId!), Is.False);
            Assert.That(await service.GetForEditAsync(legacy.Id, userId!), Is.Null);
            Assert.That(await service.GetForDeleteAsync(legacy.Id, userId!), Is.Null);
            Assert.That(await service.UpdateAsync(Change(legacy.Id), userId!), Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That(await service.DeleteAsync(legacy.Id, userId!), Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That((await FindAsync(legacy.Id))?.Name, Is.EqualTo("Legacy"));
        }
    }

    [Test]
    public async Task SamplePlace_CannotBeChangedByAnyone()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await service.GetDetailsAsync(sample.Id, UserA))?.IsOwner, Is.False);
            Assert.That(await service.UpdateAsync(Change(sample.Id), UserA), Is.EqualTo(StudyPlaceChangeResult.NotFound));
            Assert.That(await service.DeleteAsync(sample.Id, UserA), Is.EqualTo(StudyPlaceChangeResult.NotFound));
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CreateAsync_SavesTheOwnerAndTheVisibility(bool isPublic)
    {
        var model = new StudyPlaceFormViewModel
        {
            Name = "New place",
            Location = "Main Street 1",
            PlaceTypeId = LibraryTypeId,
            IsPublic = isPublic
        };

        var id = await service.CreateAsync(model, UserB);

        var saved = await FindAsync(id!.Value);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved?.OwnerId, Is.EqualTo(UserB));
            Assert.That(saved?.IsPublic, Is.EqualTo(isPublic));
        }
    }

    [TestCase(null)]
    [TestCase("")]
    public void CreateAsync_WithoutUser_IsRejected(string? userId)
    {
        var model = new StudyPlaceFormViewModel { Name = "New place", Location = "Main Street 1", PlaceTypeId = LibraryTypeId };

        Assert.That(async () => await service.CreateAsync(model, userId!), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public async Task OwnerOperations_OnThePlaceOfAnotherUser_FindNothing()
    {
        foreach (var place in new[] { publicPlaceOfA, privatePlaceOfA })
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(await service.IsOwnerAsync(place.Id, UserB), Is.False);
                Assert.That(await service.GetForEditAsync(place.Id, UserB), Is.Null);
                Assert.That(await service.GetForDeleteAsync(place.Id, UserB), Is.Null);
                Assert.That(await service.UpdateAsync(Change(place.Id), UserB), Is.EqualTo(StudyPlaceChangeResult.NotFound));
                Assert.That(await service.DeleteAsync(place.Id, UserB), Is.EqualTo(StudyPlaceChangeResult.NotFound));
                Assert.That((await FindAsync(place.Id))?.Name, Is.EqualTo(place.Name));
            }
        }
    }

    [Test]
    public async Task UpdateAsync_KeepsTheOwner()
    {
        await service.UpdateAsync(Change(privatePlaceOfA.Id, isPublic: true), UserA);

        var saved = await FindAsync(privatePlaceOfA.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(saved?.OwnerId, Is.EqualTo(UserA));
            Assert.That(saved?.IsPublic, Is.True);
        }
    }

    [Test]
    public async Task UpdateAsync_HidingAPlaceUsedByAnotherUser_ChangesNothing()
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: UserB);

        var result = await service.UpdateAsync(Change(publicPlaceOfA.Id, isPublic: false), UserA);

        var saved = await FindAsync(publicPlaceOfA.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.UsedByOthers));
            Assert.That(saved?.IsPublic, Is.True);
            Assert.That(saved?.Name, Is.EqualTo("A public"));
        }
    }

    [Test]
    public async Task UpdateAsync_OfAPublicPlaceUsedByAnotherUser_IsAllowedWhileItStaysPublic()
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: UserB);

        var result = await service.UpdateAsync(Change(publicPlaceOfA.Id, isPublic: true), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.Success));
            Assert.That((await FindAsync(publicPlaceOfA.Id))?.Name, Is.EqualTo("Changed"));
        }
    }

    [Test]
    public async Task UpdateAsync_HidingAPlaceWithOnlyOwnSessions_IsAllowed()
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate);

        var result = await service.UpdateAsync(Change(publicPlaceOfA.Id, isPublic: false), UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.Success));
            Assert.That((await FindAsync(publicPlaceOfA.Id))?.IsPublic, Is.False);
        }
    }

    [TestCase(UserB)]
    [TestCase(null)]
    public async Task DeleteAsync_OfAPlaceWithSessionsOfOthers_DeletesNothing(string? sessionOwner)
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate);
        database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: sessionOwner);

        var result = await service.DeleteAsync(publicPlaceOfA.Id, UserA);

        await using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.UsedByOthers));
            Assert.That(await FindAsync(publicPlaceOfA.Id), Is.Not.Null);
            Assert.That(await verification.StudySessions.CountAsync(), Is.EqualTo(2));
        }
    }

    [TestCase(UserB)]
    [TestCase(null)]
    public async Task GetForDeleteAsync_WithSessionsOfOthers_CountsOnlyOwnSessions(string? sessionOwner)
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate);
        database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: sessionOwner);

        var model = await service.GetForDeleteAsync(publicPlaceOfA.Id, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(model?.SessionsCount, Is.EqualTo(1));
            Assert.That(model?.IsUsedByOthers, Is.True);
        }
    }

    [Test]
    public async Task GetForDeleteAsync_WithOnlyOwnSessions_AllowsTheDeletion()
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate);

        var model = await service.GetForDeleteAsync(publicPlaceOfA.Id, UserA);

        Assert.That(model?.IsUsedByOthers, Is.False);
    }

    [Test]
    public async Task Database_RefusesToDeleteAPlaceThatStillHasSessions()
    {
        database.AddSession(publicPlaceOfA.Id, SessionDate, ownerId: UserB);

        Assert.That(
            async () => await context.StudyPlaces.Where(p => p.Id == publicPlaceOfA.Id).ExecuteDeleteAsync(),
            Throws.InstanceOf<System.Data.Common.DbException>());
        Assert.That(await context.StudySessions.CountAsync(), Is.EqualTo(1));
    }

    private static StudyPlaceEditViewModel Change(int id, bool isPublic = false) => new()
    {
        Id = id,
        Name = "Changed",
        Location = "Main Street 1",
        PlaceTypeId = LibraryTypeId,
        IsPublic = isPublic
    };

    private async Task<StudyPlace?> FindAsync(int id)
    {
        await using var verification = database.CreateContext();

        return await verification.StudyPlaces.SingleOrDefaultAsync(p => p.Id == id);
    }
}
