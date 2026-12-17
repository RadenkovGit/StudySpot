using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;
using StudySpot.ViewModels.Account;

namespace StudySpot.Tests.Services;

// The service runs with the real Identity configuration of the application.
[TestFixture]
[Category("Database")]
public class AdministratorProvisioningServiceTests
{
    private const string Email = "admin@example.test";
    private const string Password = "Test-Passw0rd";

    private readonly CommandRecorder commands = new();

    private StudySpotApplication application = null!;

    [SetUp]
    public void SetUp()
    {
        commands.Reset();
        application = new StudySpotApplication { Interceptor = commands };
    }

    [TearDown]
    public void TearDown() => application.Dispose();

    [Test]
    public async Task CreateFirstAsync_CreatesAnAccountWithBothRoles()
    {
        var result = await CreateAsync(Model(Email));

        using var scope = application.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(Email);

        Assert.That(result.Succeeded, Is.True);
        Assert.That(user, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(user.Email, Is.EqualTo(Email));
            Assert.That(user.UserName, Is.EqualTo(Email));
            Assert.That(user.LockoutEnabled, Is.True);
            Assert.That(user.PasswordHash, Is.Not.Empty.And.Not.Contains(Password));
            Assert.That(await users.CheckPasswordAsync(user, Password), Is.True);
            Assert.That(await users.GetRolesAsync(user),
                Is.EquivalentTo(new[] { RoleConstants.User, RoleConstants.Administrator }));
        }
    }

    [Test]
    public async Task CreateFirstAsync_TrimsTheEmailAsRegistrationDoes()
    {
        var result = await CreateAsync(Model($"  {Email} "));

        Assert.That(result.Succeeded, Is.True);
        Assert.That(await CountAsync(context => context.Users.Where(u => u.UserName == Email && u.Email == Email)), Is.EqualTo(1));
    }

    [TestCase("", Password, "The Email field is required.")]
    [TestCase("not-an-email", Password, "not a valid e-mail address")]
    [TestCase("two words@example.test", Password, "is invalid")]
    [TestCase(Email, "", "The Password field is required.")]
    [TestCase(Email, "Abcde1x", "minimum length of 8")]
    [TestCase(Email, "abcdefg1", "The password needs an uppercase letter")]
    [TestCase(Email, "Abcdefgh", "The password needs an uppercase letter")]
    public async Task CreateFirstAsync_WithInvalidInput_CreatesNothing(string email, string password, string message)
    {
        var result = await CreateAsync(Model(email, password));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Errors.Select(e => e.Description), Has.Some.Contains(message));
            Assert.That(await CountAsync(context => context.Users), Is.Zero);
        }
    }

    [Test]
    public async Task CreateFirstAsync_WithDifferentPasswords_CreatesNothing()
    {
        var model = new RegisterViewModel { Email = Email, Password = Password, ConfirmPassword = "Other-Passw0rd" };

        var result = await CreateAsync(model);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Errors.Select(e => e.Description), Is.EqualTo(new[] { "The passwords do not match." }));
            Assert.That(await CountAsync(context => context.Users), Is.Zero);
        }
    }

    [TestCase(Email)]
    [TestCase("ADMIN@EXAMPLE.TEST")]
    public async Task CreateFirstAsync_ForTheEmailOfARegularAccount_LeavesItUnchanged(string email)
    {
        await RegisterAsync(Email, "Member-Passw0rd");
        var before = await SnapshotAsync();

        var result = await CreateAsync(Model(email));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Errors.Select(e => e.Description),
                Is.EqualTo(new[] { AdministratorProvisioningService.EmailTakenMessage }));
            Assert.That(await SnapshotAsync(), Is.EqualTo(before));
        }
    }

    // Registration always uses the email as the user name, but an account is refused by its email alone too.
    [Test]
    public async Task CreateFirstAsync_ForTheEmailOfAnAccountWithAnotherUserName_LeavesItUnchanged()
    {
        using (var scope = application.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.CreateAsync(new ApplicationUser { UserName = "member", Email = Email });
        }

        var before = await SnapshotAsync();

        var result = await CreateAsync(Model(Email));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Errors.Select(e => e.Description),
                Is.EqualTo(new[] { AdministratorProvisioningService.EmailTakenMessage }));
            Assert.That(await SnapshotAsync(), Is.EqualTo(before));
        }
    }

    [TestCase("second@example.test")]
    [TestCase(Email)]
    public async Task CreateFirstAsync_WhenAnAdministratorExists_ChangesNothing(string email)
    {
        await CreateAsync(Model(Email));
        await RegisterAsync("member@example.test", "Member-Passw0rd");
        var before = await SnapshotAsync();

        var result = await CreateAsync(Model(email, "Another-Passw0rd"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Errors.Select(e => e.Code),
                Is.EqualTo(new[] { AdministratorProvisioningService.AdministratorExistsCode }));
            Assert.That(await SnapshotAsync(), Is.EqualTo(before));
        }
    }

    [Test]
    public async Task AdministratorExistsAsync_CountsOnlyTheAdministratorRole()
    {
        var atStart = await ExistsAsync();
        await RegisterAsync("member@example.test", Password);
        var withAMember = await ExistsAsync();
        await CreateAsync(Model(Email));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(atStart, Is.False);
            Assert.That(withAMember, Is.False);
            Assert.That(await ExistsAsync(), Is.True);
        }
    }

    [Test]
    public async Task CreateFirstAsync_WhenTheRoleAssignmentFails_LeavesNoAccount()
    {
        using var host = application.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddScoped<IUserValidator<ApplicationUser>, RejectSavedUserValidator>()));

        var result = await CreateAsync(Model(Email), host.Services);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Errors.Select(e => e.Code), Is.EqualTo(new[] { "Rejected" }));
            Assert.That(await CountAsync(context => context.Users), Is.Zero);
            Assert.That(await CountAsync(context => context.UserRoles), Is.Zero);
        }
    }

    [TestCase(RoleConstants.User)]
    [TestCase(RoleConstants.Administrator)]
    public async Task CreateFirstAsync_WhenARoleIsMissing_LeavesNoAccount(string roleName)
    {
        await DeleteRoleAsync(roleName);

        Assert.That(() => CreateAsync(Model(Email)), Throws.InvalidOperationException);
        Assert.That(await CountAsync(context => context.Users), Is.Zero);
    }

    [Test]
    public async Task CreateFirstAsync_WhenSavingTheRolesFails_LeavesNoAccount()
    {
        _ = application.Services;
        commands.FailOn = "INSERT INTO \"AspNetUserRoles\"";

        Assert.That(() => CreateAsync(Model(Email)), Throws.InstanceOf<Exception>());

        commands.FailOn = null;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await CountAsync(context => context.Users), Is.Zero);
            Assert.That(await CountAsync(context => context.UserRoles), Is.Zero);
        }
    }

    // On SQL Server this order makes a second attempt wait, so it must not be changed.
    [Test]
    public async Task CreateFirstAsync_LocksTheRoleBeforeLookingForAnAdministrator()
    {
        _ = application.Services;
        commands.Texts.Clear();

        await CreateAsync(Model(Email));

        var locked = commands.Texts.FindIndex(t => t.Contains("UPDATE \"AspNetRoles\""));
        var checkedForOne = commands.Texts.FindIndex(t => t.Contains("\"AspNetUserRoles\""));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(locked, Is.Zero);
            Assert.That(checkedForOne, Is.GreaterThan(locked));
        }
    }

    // A database in a file, so that every attempt has its own connection and transaction.
    [Test]
    public async Task CreateFirstAsync_WithSimultaneousAttempts_CreatesOneAdministrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"studyspot-{Guid.NewGuid():N}.db");

        try
        {
            using var shared = new StudySpotApplication { ConnectionString = $"Data Source={path};Foreign Keys=True" };
            var services = shared.Services;

            var results = await Task.WhenAll(Enumerable.Range(1, 6)
                .Select(number => Task.Run(() => CreateAsync(Model($"admin{number}@example.test"), services))));

            using var scope = services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(results.Count(r => r.Succeeded), Is.EqualTo(1));
                Assert.That(results.Where(r => !r.Succeeded).SelectMany(r => r.Errors).Select(e => e.Code),
                    Is.All.EqualTo(AdministratorProvisioningService.AdministratorExistsCode));
                Assert.That(await context.Users.CountAsync(), Is.EqualTo(1));
                Assert.That(await context.UserRoles.CountAsync(), Is.EqualTo(2));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }

    private static RegisterViewModel Model(string email, string password = Password)
        => new() { Email = email, Password = password, ConfirmPassword = password };

    private async Task<IdentityResult> CreateAsync(RegisterViewModel model, IServiceProvider? services = null)
    {
        using var scope = (services ?? application.Services).CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IAdministratorProvisioningService>().CreateFirstAsync(model);
    }

    private async Task<bool> ExistsAsync()
    {
        using var scope = application.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IAdministratorProvisioningService>().AdministratorExistsAsync();
    }

    // As the registration page does it.
    private async Task RegisterAsync(string email, string password)
    {
        using var scope = application.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();

        var result = await accounts.RegisterAsync(new ApplicationUser { UserName = email, Email = email }, password);

        Assert.That(result.Succeeded, Is.True);
    }

    private async Task DeleteRoleAsync(string roleName)
    {
        using var scope = application.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        await roles.DeleteAsync((await roles.FindByNameAsync(roleName))!);
    }

    private async Task<int> CountAsync<T>(Func<StudySpotDbContext, IQueryable<T>> query)
    {
        using var scope = application.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<StudySpotDbContext>()).CountAsync();
    }

    // Everything about the accounts and their roles that an attempt must not change.
    private async Task<string> SnapshotAsync()
    {
        using var scope = application.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<StudySpotDbContext>();

        var users = await context.Users.AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => $"{u.Id}|{u.UserName}|{u.Email}|{u.PasswordHash}|{u.SecurityStamp}|{u.ConcurrencyStamp}")
            .ToListAsync();
        var roles = await context.UserRoles.AsNoTracking()
            .OrderBy(r => r.UserId)
            .ThenBy(r => r.RoleId)
            .Select(r => $"{r.UserId}|{r.RoleId}")
            .ToListAsync();

        return string.Join("\n", users.Concat(roles));
    }

    // Keeps the commands in their order and can make one of them fail.
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        public List<string> Texts { get; } = new();

        public string? FailOn { get; set; }

        public void Reset()
        {
            Texts.Clear();
            FailOn = null;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);

            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);

            return ValueTask.FromResult(result);
        }

        private void Record(DbCommand command)
        {
            Texts.Add(command.CommandText);

            if (FailOn != null && command.CommandText.Contains(FailOn, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Thrown by the test.");
            }
        }
    }
}
