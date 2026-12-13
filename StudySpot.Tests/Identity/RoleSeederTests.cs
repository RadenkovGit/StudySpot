using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Identity;

[TestFixture]
[Category("Database")]
public class RoleSeederTests
{
    private StudySpotApplication application = null!;
    private IServiceScope scope = null!;

    private RoleManager<IdentityRole> Roles => scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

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

    [TestCase(RoleConstants.User, "USER")]
    [TestCase(RoleConstants.Administrator, "ADMINISTRATOR")]
    public async Task Startup_CreatesTheRoleWithItsNormalizedName(string roleName, string normalizedName)
    {
        var role = await Roles.FindByNameAsync(roleName);

        Assert.That(role, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(role.Name, Is.EqualTo(roleName));
            Assert.That(role.NormalizedName, Is.EqualTo(normalizedName));
        }
    }

    [Test]
    public async Task SeedRoles_RunAgain_KeepsTheSameTwoRoles()
    {
        var before = ReadRoles();

        await application.Services.SeedRolesAsync();
        await application.Services.SeedRolesAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Has.Count.EqualTo(2));
            Assert.That(ReadRoles(), Is.EqualTo(before));
        }
    }

    [TestCase(RoleConstants.User, RoleConstants.Administrator)]
    [TestCase(RoleConstants.Administrator, RoleConstants.User)]
    public async Task SeedRoles_WhenOneRoleIsMissing_CreatesOnlyThatRole(string missing, string existing)
    {
        await DeleteRoleAsync(missing);
        var existingId = (await Roles.FindByNameAsync(existing))!.Id;

        await application.Services.SeedRolesAsync();

        var kept = await Roles.FindByNameAsync(existing);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReadRoles(), Has.Count.EqualTo(2));
            Assert.That(await Roles.RoleExistsAsync(missing), Is.True);
            Assert.That(kept?.Id, Is.EqualTo(existingId));
        }
    }

    [Test]
    public async Task SeedRoles_KeepsOtherRoles()
    {
        await Roles.CreateAsync(new IdentityRole("Moderator"));
        await DeleteRoleAsync(RoleConstants.User);
        await DeleteRoleAsync(RoleConstants.Administrator);

        await application.Services.SeedRolesAsync();

        Assert.That(
            ReadRoles().Select(r => r.Name),
            Is.EquivalentTo(new[] { "Moderator", RoleConstants.User, RoleConstants.Administrator }));
    }

    [TestCase(RoleConstants.User)]
    [TestCase(RoleConstants.Administrator)]
    public async Task SeededRole_CanBeAssignedToAUser(string roleName)
    {
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "maria@example.test", Email = "maria@example.test" };
        await users.CreateAsync(user, "Test-Passw0rd");

        var result = await users.AddToRoleAsync(user, roleName);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Succeeded, Is.True);
            Assert.That(await users.GetRolesAsync(user), Is.EqualTo(new[] { roleName }));
        }
    }

    [Test]
    public void Startup_WhenARoleCannotBeCreated_Fails()
    {
        using var untouched = new StudySpotApplication();
        using var failing = untouched.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddScoped<IRoleValidator<IdentityRole>, RejectingRoleValidator>()));

        Assert.That(
            () => failing.Services,
            Throws.InvalidOperationException.With.Message.Contains(RejectingRoleValidator.Reason));
    }

    private List<(string Id, string? Name, string? ConcurrencyStamp)> ReadRoles()
    {
        using var readScope = application.Services.CreateScope();

        return readScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().Roles
            .OrderBy(r => r.Name)
            .AsEnumerable()
            .Select(r => (r.Id, r.Name, r.ConcurrencyStamp))
            .ToList();
    }

    private async Task DeleteRoleAsync(string roleName)
    {
        var result = await Roles.DeleteAsync((await Roles.FindByNameAsync(roleName))!);

        Assert.That(result.Succeeded, Is.True);
    }

    private sealed class RejectingRoleValidator : IRoleValidator<IdentityRole>
    {
        public const string Reason = "Rejected by the test.";

        public Task<IdentityResult> ValidateAsync(RoleManager<IdentityRole> manager, IdentityRole role)
            => Task.FromResult(IdentityResult.Failed(new IdentityError { Description = Reason }));
    }
}
