using StudySpot.Data;
using StudySpot.Services;
using StudySpot.ViewModels.Account;

namespace StudySpot.Commands;

// Creates the first administrator from the terminal and ends without starting the web server:
// dotnet run --project StudySpot --launch-profile http -- create-admin
public static class CreateAdminCommand
{
    public const string Name = "create-admin";

    public const string Usage = "Unsupported arguments. The only command is create-admin, without anything after it. "
        + "The email and the password are asked for, never passed as arguments.";

    public const int Created = 0;
    public const int Failed = 1;
    public const int CannotRun = 2;
    public const int AlreadyExists = 3;
    public const int Cancelled = 4;

    // A first argument that is not a setting is meant as a command, so a misspelled one does not start the server.
    public static bool IsRequested(string[] args)
        => args.Any(a => a.TrimStart('-', '/').StartsWith(Name, StringComparison.OrdinalIgnoreCase))
            || (args.Length > 0 && !args[0].StartsWith('-') && !args[0].StartsWith('/') && !args[0].Contains('='));

    public static async Task<int> RunAsync(IServiceProvider services, IHostEnvironment environment, ITerminal terminal)
    {
        if (!environment.IsDevelopment())
        {
            terminal.WriteLine($"{Name} works only in the Development environment.");

            return CannotRun;
        }

        if (!terminal.IsInteractive)
        {
            terminal.WriteLine($"{Name} needs an interactive terminal. Its input and output must not be redirected.");

            return CannotRun;
        }

        try
        {
            await services.SeedRolesAsync();

            await using var scope = services.CreateAsyncScope();
            var provisioning = scope.ServiceProvider.GetRequiredService<IAdministratorProvisioningService>();

            // Checked before the questions too, so nobody types a password for nothing.
            if (await provisioning.AdministratorExistsAsync())
            {
                terminal.WriteLine(AdministratorProvisioningService.AdministratorExistsMessage);

                return AlreadyExists;
            }

            return await CreateAsync(provisioning, terminal);
        }
        catch (Exception exception)
        {
            // Nothing above can handle it. The messages of Identity and the database never hold the password.
            terminal.WriteLine($"The administrator could not be created: {exception.GetBaseException().Message}");
            terminal.WriteLine("Check that the database exists and that the migrations are applied.");

            return Failed;
        }
    }

    private static async Task<int> CreateAsync(IAdministratorProvisioningService provisioning, ITerminal terminal)
    {
        terminal.WriteLine("Create the first administrator account. Press Escape or Ctrl+C to cancel.");

        var email = terminal.ReadLine("Email: ");
        var password = email == null ? null : terminal.ReadPassword("Password: ");
        var confirmation = password == null ? null : terminal.ReadPassword("Confirm password: ");

        if (confirmation == null)
        {
            terminal.WriteLine("Cancelled. No account was created.");

            return Cancelled;
        }

        var result = await provisioning.CreateFirstAsync(
            new RegisterViewModel { Email = email!, Password = password!, ConfirmPassword = confirmation });

        if (result.Succeeded)
        {
            terminal.WriteLine("The administrator account was created. You can now sign in with it.");

            return Created;
        }

        foreach (var error in result.Errors)
        {
            terminal.WriteLine(error.Description);
        }

        terminal.WriteLine("No account was created.");

        return result.Errors.Any(e => e.Code == AdministratorProvisioningService.AdministratorExistsCode)
            ? AlreadyExists
            : Failed;
    }
}
