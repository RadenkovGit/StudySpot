using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using StudySpot.Commands;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Commands;

[TestFixture]
[Category("Database")]
public class CreateAdminCommandTests
{
    private const string Email = "admin@example.test";
    private const string Password = "Test-Passw0rd";

    private readonly Outage outage = new();

    private StudySpotApplication application = null!;

    [SetUp]
    public void SetUp()
    {
        outage.IsActive = false;
        application = new StudySpotApplication { Interceptor = outage };
    }

    [TearDown]
    public void TearDown() => application.Dispose();

    [Test]
    public async Task RunAsync_AsksForTheAccountAndCreatesIt()
    {
        var terminal = new FakeTerminal(Email, Password, Password);

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.Created));
            Assert.That(terminal.Questions, Is.EqualTo(new[] { "Email: ", "Password: ", "Confirm password: " }));
            Assert.That(terminal.Hidden, Is.EqualTo(new[] { "Password: ", "Confirm password: " }));
            Assert.That(terminal.Text, Does.Contain("The administrator account was created.").And.Not.Contain(Password));
            Assert.That(await CountUsersAsync(), Is.EqualTo(1));
        }
    }

    [Test]
    public async Task RunAsync_AddsMissingRolesFirst()
    {
        using (var scope = application.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<StudySpotDbContext>().Roles.ExecuteDeleteAsync();
        }

        var exitCode = await RunAsync(new FakeTerminal(Email, Password, Password));

        Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.Created));
    }

    [Test]
    public async Task RunAsync_WhenRepeated_ReportsTheAdministratorWithoutAsking()
    {
        await RunAsync(new FakeTerminal(Email, Password, Password));
        var terminal = new FakeTerminal("second@example.test", Password, Password);

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.AlreadyExists));
            Assert.That(terminal.Questions, Is.Empty);
            Assert.That(terminal.Output, Is.EqualTo(new[] { AdministratorProvisioningService.AdministratorExistsMessage }));
            Assert.That(await CountUsersAsync(), Is.EqualTo(1));
        }
    }

    // Another run creates the administrator while this one is waiting for the password.
    [Test]
    public async Task RunAsync_WhenAnAdministratorAppearsMeanwhile_CreatesNoSecondOne()
    {
        var terminal = new InterruptedTerminal(
            new FakeTerminal("second@example.test", Password, Password),
            () => RunAsync(new FakeTerminal(Email, Password, Password)));

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.AlreadyExists));
            Assert.That(await CountUsersAsync(), Is.EqualTo(1));
        }
    }

    [TestCase("Production")]
    [TestCase("Staging")]
    [TestCase("Testing")]
    public async Task RunAsync_OutsideDevelopment_DoesNothing(string environment)
    {
        var terminal = new FakeTerminal(Email, Password, Password);

        var exitCode = await RunAsync(terminal, environment);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.CannotRun));
            Assert.That(terminal.Questions, Is.Empty);
            Assert.That(terminal.Text, Does.Contain("only in the Development environment"));
            Assert.That(await CountUsersAsync(), Is.Zero);
        }
    }

    [Test]
    public async Task RunAsync_WithoutAnInteractiveTerminal_DoesNothing()
    {
        var terminal = new FakeTerminal(Email, Password, Password) { IsInteractive = false };

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.CannotRun));
            Assert.That(terminal.Questions, Is.Empty);
            Assert.That(terminal.Text, Does.Contain("needs an interactive terminal"));
            Assert.That(await CountUsersAsync(), Is.Zero);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public async Task RunAsync_WhenCancelled_CreatesNothing(int answeredQuestions)
    {
        var terminal = new FakeTerminal(new[] { Email, Password }.Take(answeredQuestions).ToArray());

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.Cancelled));
            // Nothing is asked after the cancelled question.
            Assert.That(terminal.Questions, Has.Count.EqualTo(answeredQuestions + 1));
            Assert.That(terminal.Text, Does.Contain("Cancelled. No account was created."));
            Assert.That(await CountUsersAsync(), Is.Zero);
        }
    }

    [TestCase("not-an-email", Password, Password, "not a valid e-mail address")]
    [TestCase(Email, "weakpassword", "weakpassword", "needs an uppercase letter")]
    [TestCase(Email, Password, "Other-Passw0rd", "The passwords do not match.")]
    public async Task RunAsync_WithInvalidAnswers_SaysWhatIsWrong(
        string email, string password, string confirmation, string message)
    {
        var terminal = new FakeTerminal(email, password, confirmation);

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.Failed));
            Assert.That(terminal.Text, Does.Contain(message).And.Contain("No account was created."));
            Assert.That(terminal.Text, Does.Not.Contain(password).And.Not.Contain(confirmation));
            Assert.That(await CountUsersAsync(), Is.Zero);
        }
    }

    [Test]
    public async Task RunAsync_WhenTheDatabaseFails_ReportsItWithoutAStackTrace()
    {
        _ = application.Services;
        outage.IsActive = true;
        var terminal = new FakeTerminal(Email, Password, Password);

        var exitCode = await RunAsync(terminal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.Failed));
            Assert.That(terminal.Text, Does.Contain("could not be created: The database is away.")
                .And.Contain("migrations")
                .And.Not.Contain("   at ")
                .And.Not.Contain(Password));
        }
    }

    private Task<int> RunAsync(ITerminal terminal, string environment = "Development")
        => CreateAdminCommand.RunAsync(application.Services, new HostingEnvironment { EnvironmentName = environment }, terminal);

    private async Task<int> CountUsersAsync()
    {
        using var scope = application.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.CountAsync();
    }

    // Does something else before the first password is typed.
    private sealed class InterruptedTerminal(FakeTerminal terminal, Func<Task<int>> meanwhile) : ITerminal
    {
        private bool interrupted;

        public bool IsInteractive => true;

        public string? ReadLine(string prompt) => terminal.ReadLine(prompt);

        public string? ReadPassword(string prompt)
        {
            if (!interrupted)
            {
                interrupted = true;
                Task.Run(meanwhile).GetAwaiter().GetResult();
            }

            return terminal.ReadPassword(prompt);
        }

        public void WriteLine(string message) => terminal.WriteLine(message);
    }

    private sealed class Outage : DbCommandInterceptor
    {
        public bool IsActive { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
            => IsActive
                ? throw new InvalidOperationException("The database is away.")
                : ValueTask.FromResult(result);
    }
}
