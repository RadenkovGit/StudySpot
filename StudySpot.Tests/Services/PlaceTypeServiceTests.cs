using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Admin;
using StudySpot.ViewModels.Pagination;
using StudySpot.ViewModels.StudyPlaces;
using static StudySpot.Tests.Infrastructure.TestDatabase;

namespace StudySpot.Tests.Services;

[TestFixture]
[Category("Database")]
public class PlaceTypeServiceTests
{
    // A seeded type that none of the places of these tests uses unless a test says so.
    private const int OtherTypeId = 5;

    private TestDatabase database = null!;

    [SetUp]
    public void SetUp() => database = new TestDatabase();

    [TearDown]
    public void TearDown() => database.Dispose();

    [Test]
    public async Task GetPageAsync_ListsTheTypesByNameWithAllTheirPlaces()
    {
        database.AddPlace("Public", isPublic: true);
        database.AddPlace("Private of A");
        database.AddPlace("Private of B", ownerId: UserB);
        database.AddPlace("Without owner", ownerId: null);
        database.AddPlace("Bean Bar", placeTypeId: CafeTypeId);

        var result = await GetPageAsync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Items.Select(t => t.Name),
                Is.EqualTo(new[] { "Cafe", "Home", "Library", "Other", "University" }));
            Assert.That(result.Items.Select(t => t.PlacesCount), Is.EqualTo(new[] { 1, 0, 4, 0, 0 }));
            Assert.That(result.Items[2].Id, Is.EqualTo(LibraryTypeId));
            Assert.That(result.Pagination.TotalItems, Is.EqualTo(5));
        }
    }

    [TestCase(1, 1, 10, "Cafe")]
    [TestCase(2, 2, 10, "Type 07")]
    [TestCase(3, 3, 3, "Type 17")]
    [TestCase(0, 1, 10, "Cafe")]
    [TestCase(99, 3, 3, "Type 17")]
    public async Task GetPageAsync_ShowsTenTypesOnAPage(int requested, int current, int count, string first)
    {
        AddTypes(18);

        var result = await GetPageAsync(requested);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Pagination.CurrentPage, Is.EqualTo(current));
            Assert.That(result.Pagination.TotalPages, Is.EqualTo(3));
            Assert.That(result.Items, Has.Count.EqualTo(count));
            Assert.That(result.Items[0].Name, Is.EqualTo(first));
        }
    }

    [Test]
    public async Task GetPageAsync_WithoutTypes_IsOneEmptyPage()
    {
        using (var context = database.CreateContext())
        {
            await context.PlaceTypes.ExecuteDeleteAsync();
        }

        var result = await GetPageAsync(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Items, Is.Empty);
            Assert.That(result.Pagination.TotalPages, Is.EqualTo(1));
        }
    }

    [Test]
    public async Task GetPageAsync_UsesTheSameNumberOfQueriesForAnyNumberOfTypes()
    {
        var counter = new QueryCounter();
        AddTypes(8);
        database.AddPlace("Bean Bar", placeTypeId: CafeTypeId);
        using var context = database.CreateContext(counter);

        await new PlaceTypeService(context).GetPageAsync(1);

        Assert.That(counter.Count, Is.EqualTo(2));
    }

    [Test]
    public async Task GetForEditAsync_AndGetForDeleteAsync_DescribeTheType()
    {
        database.AddPlace("Private of B", ownerId: UserB, placeTypeId: CafeTypeId);
        using var context = database.CreateContext();
        var service = new PlaceTypeService(context);

        var edit = await service.GetForEditAsync(CafeTypeId);
        var delete = await service.GetForDeleteAsync(CafeTypeId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(edit?.Name, Is.EqualTo("Cafe"));
            Assert.That(delete?.Id, Is.EqualTo(CafeTypeId));
            Assert.That(delete?.Name, Is.EqualTo("Cafe"));
            Assert.That(delete?.PlacesCount, Is.EqualTo(1));
            Assert.That(delete?.IsLastType, Is.False);
            Assert.That(delete?.CanDelete, Is.False);
            Assert.That(await service.GetForEditAsync(999), Is.Null);
            Assert.That(await service.GetForDeleteAsync(999), Is.Null);
        }
    }

    [Test]
    public async Task CreateAsync_AddsTheType()
    {
        var result = await CreateAsync("Coworking space");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.Success));
            Assert.That(Names(), Has.Exactly(1).EqualTo("Coworking space"));
            Assert.That(Names(), Has.Count.EqualTo(6));
        }
    }

    [TestCase("Library")]
    [TestCase("LIBRARY")]
    [TestCase("library")]
    public async Task CreateAsync_WithATakenName_AddsNothing(string name)
    {
        var result = await CreateAsync(name);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.DuplicateName));
            Assert.That(Names(), Has.Count.EqualTo(5));
        }
    }

    // The form trims the name. A stored name with spaces around it still counts as the same name.
    [Test]
    public async Task CreateAsync_IgnoresTheSpacesAroundAStoredName()
    {
        using (var context = database.CreateContext())
        {
            context.PlaceTypes.Add(new PlaceType { Name = " Lab " });
            await context.SaveChangesAsync();
        }

        Assert.That(await CreateAsync("lab"), Is.EqualTo(PlaceTypeChangeResult.DuplicateName));
    }

    // SQLite only ignores the casing of the Latin letters, so the service has to compare these itself.
    [Test]
    public async Task CreateAsync_IgnoresTheCasingOfAnyAlphabet()
    {
        await CreateAsync("Читалня");

        Assert.That(await CreateAsync("ЧИТАЛНЯ"), Is.EqualTo(PlaceTypeChangeResult.DuplicateName));
    }

    [Test]
    public async Task CreateAsync_WhenTheSameNameIsAddedInTheMeantime_ReportsADuplicate()
    {
        var other = new BeforeCommandInterceptor("INSERT INTO \"PlaceTypes\"",
            command => BeforeCommandInterceptor.Execute(command, "INSERT INTO \"PlaceTypes\" (\"Name\") VALUES ('Lab')"));
        using var context = database.CreateContext(other);

        var result = await new PlaceTypeService(context).CreateAsync(Form("Lab"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(other.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.DuplicateName));
            Assert.That(Names(), Has.Exactly(1).EqualTo("Lab"));
        }
    }

    [Test]
    public void CreateAsync_WithAnotherDatabaseError_DoesNotHideIt()
    {
        var failure = new BeforeCommandInterceptor("INSERT INTO \"PlaceTypes\"",
            _ => throw new SqliteException("Disk failure.", 10));
        using var context = database.CreateContext(failure);
        var service = new PlaceTypeService(context);

        Assert.That(async () => await service.CreateAsync(Form("Lab")), Throws.InstanceOf<DbUpdateException>());
        Assert.That(Names(), Has.Count.EqualTo(5));
    }

    [TestCase("Reading room")]
    [TestCase("Library")]
    [TestCase("LIBRARY")]
    public async Task UpdateAsync_RenamesTheTypeAndKeepsItsPlaces(string name)
    {
        var place = database.AddPlace("Private of B", ownerId: UserB);

        var result = await UpdateAsync(LibraryTypeId, name);

        using var context = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.Success));
            Assert.That((await context.PlaceTypes.FindAsync(LibraryTypeId))?.Name, Is.EqualTo(name));
            Assert.That((await context.StudyPlaces.FindAsync(place.Id))?.PlaceTypeId, Is.EqualTo(LibraryTypeId));
            Assert.That(Names(), Has.Count.EqualTo(5));
        }
    }

    [TestCase("Cafe")]
    [TestCase("cAFE")]
    public async Task UpdateAsync_ToTheNameOfAnotherType_ChangesNothing(string name)
    {
        var result = await UpdateAsync(LibraryTypeId, name);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.DuplicateName));
            Assert.That(Names(), Has.Exactly(1).EqualTo("Library"));
            Assert.That(Names(), Has.Exactly(1).EqualTo("Cafe"));
        }
    }

    [Test]
    public async Task UpdateAsync_ForAMissingType_FindsNothing()
    {
        var result = await UpdateAsync(999, "Lab");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.NotFound));
            Assert.That(Names(), Has.Count.EqualTo(5).And.None.EqualTo("Lab"));
        }
    }

    [Test]
    public async Task UpdateAsync_WhenTheSameNameIsTakenInTheMeantime_ReportsADuplicate()
    {
        var other = new BeforeCommandInterceptor("UPDATE \"PlaceTypes\"", command => BeforeCommandInterceptor.Execute(
            command, "UPDATE \"PlaceTypes\" SET \"Name\" = 'Lab' WHERE \"Id\" = 2"));
        using var context = database.CreateContext(other);

        var result = await new PlaceTypeService(context).UpdateAsync(LibraryTypeId, Form("Lab"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(other.HasRun, Is.True);
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.DuplicateName));
            Assert.That(Names(), Has.Exactly(1).EqualTo("Library"));
        }
    }

    [Test]
    public void UpdateAsync_WithAnotherDatabaseError_DoesNotHideIt()
    {
        var failure = new BeforeCommandInterceptor("UPDATE \"PlaceTypes\"",
            _ => throw new SqliteException("Disk failure.", 10));
        using var context = database.CreateContext(failure);
        var service = new PlaceTypeService(context);

        Assert.That(async () => await service.UpdateAsync(LibraryTypeId, Form("Lab")),
            Throws.InstanceOf<SqliteException>());
    }

    [Test]
    public async Task DeleteAsync_RemovesAnUnusedType()
    {
        var result = await DeleteAsync(OtherTypeId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.Success));
            Assert.That(Names(), Has.Count.EqualTo(4).And.None.EqualTo("Other"));
        }
    }

    [TestCase(UserA, true)]
    [TestCase(UserB, false)]
    [TestCase(null, false)]
    public async Task DeleteAsync_OfAUsedType_KeepsTheTypeAndThePlace(string? ownerId, bool isPublic)
    {
        var place = database.AddPlace("Attic", placeTypeId: OtherTypeId, ownerId: ownerId, isPublic: isPublic);

        var result = await DeleteAsync(OtherTypeId);

        using var context = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.InUse));
            Assert.That(Names(), Has.Count.EqualTo(5));
            Assert.That((await context.StudyPlaces.FindAsync(place.Id))?.PlaceTypeId, Is.EqualTo(OtherTypeId));
        }
    }

    [Test]
    public async Task DeleteAsync_OfTheOnlyType_KeepsIt()
    {
        using (var context = database.CreateContext())
        {
            await context.PlaceTypes.Where(t => t.Id != OtherTypeId).ExecuteDeleteAsync();
        }

        var result = await DeleteAsync(OtherTypeId);

        using var verification = database.CreateContext();
        var page = await new PlaceTypeService(verification).GetForDeleteAsync(OtherTypeId);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.LastType));
            Assert.That(Names(), Is.EqualTo(new[] { "Other" }));
            Assert.That(page?.IsLastType, Is.True);
            Assert.That(page?.CanDelete, Is.False);
        }
    }

    [Test]
    public async Task DeleteAsync_ForAMissingType_FindsNothing()
    {
        var result = await DeleteAsync(999);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(PlaceTypeChangeResult.NotFound));
            Assert.That(Names(), Has.Count.EqualTo(5));
        }
    }

    // On SQL Server this order makes another deletion and a new place wait, so it must not be changed.
    [Test]
    public async Task DeleteAsync_LocksAllTypesBeforeLookingAtThem()
    {
        var commands = new CommandList();
        using var context = database.CreateContext(commands);

        await new PlaceTypeService(context).DeleteAsync(OtherTypeId);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(commands.Commands[0], Does.StartWith("UPDATE \"PlaceTypes\"").And.Not.Contain("WHERE"));
            Assert.That(commands.Commands[^1], Does.StartWith("DELETE FROM \"PlaceTypes\""));
        }
    }

    [Test]
    public async Task SavingAPlace_LocksItsTypeFirst()
    {
        var place = database.AddPlace("Attic");
        var commands = new CommandList();
        using var context = database.CreateContext(commands);
        var service = new StudyPlaceService(context);
        var model = new StudyPlaceEditViewModel
        {
            Id = place.Id,
            Name = "Attic",
            Location = "Main Street 1",
            PlaceTypeId = CafeTypeId,
            IsPublic = true
        };

        await service.CreateAsync(model, UserA);
        var firstOfCreate = commands.Commands[0];
        commands.Commands.Clear();
        await service.UpdateAsync(model, UserA);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstOfCreate, Does.StartWith("UPDATE \"PlaceTypes\""));
            Assert.That(commands.Commands[0], Does.StartWith("UPDATE \"PlaceTypes\""));
        }
    }

    [Test]
    public async Task UpdatingAPlaceToAMissingType_ChangesNothing()
    {
        var place = database.AddPlace("Attic");
        using var context = database.CreateContext();
        var model = new StudyPlaceEditViewModel
        {
            Id = place.Id,
            Name = "Cellar",
            Location = "Main Street 1",
            PlaceTypeId = 999
        };

        var result = await new StudyPlaceService(context).UpdateAsync(model, UserA);

        using var verification = database.CreateContext();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.EqualTo(StudyPlaceChangeResult.PlaceTypeNotFound));
            Assert.That((await verification.StudyPlaces.FindAsync(place.Id))?.Name, Is.EqualTo("Attic"));
        }
    }

    // The last guard, whatever the code above the database does.
    [Test]
    public void TheDatabase_RefusesToDeleteAUsedType()
    {
        database.AddPlace("Attic", placeTypeId: OtherTypeId);
        using var context = database.CreateContext();

        Assert.That(async () => await context.PlaceTypes.Where(t => t.Id == OtherTypeId).ExecuteDeleteAsync(),
            Throws.InstanceOf<SqliteException>());
    }

    private static PlaceTypeFormViewModel Form(string name) => new() { Name = name };

    private async Task<PagedResult<PlaceTypeListItemViewModel>> GetPageAsync(int page)
    {
        using var context = database.CreateContext();

        return await new PlaceTypeService(context).GetPageAsync(page);
    }

    private async Task<PlaceTypeChangeResult> CreateAsync(string name)
    {
        using var context = database.CreateContext();

        return await new PlaceTypeService(context).CreateAsync(Form(name));
    }

    private async Task<PlaceTypeChangeResult> UpdateAsync(int id, string name)
    {
        using var context = database.CreateContext();

        return await new PlaceTypeService(context).UpdateAsync(id, Form(name));
    }

    private async Task<PlaceTypeChangeResult> DeleteAsync(int id)
    {
        using var context = database.CreateContext();

        return await new PlaceTypeService(context).DeleteAsync(id);
    }

    private List<string> Names()
    {
        using var context = database.CreateContext();

        return context.PlaceTypes.Select(t => t.Name).ToList();
    }

    private void AddTypes(int count)
    {
        using var context = database.CreateContext();
        context.PlaceTypes.AddRange(Enumerable.Range(1, count).Select(n => new PlaceType { Name = $"Type {n:00}" }));
        context.SaveChanges();
    }
}
