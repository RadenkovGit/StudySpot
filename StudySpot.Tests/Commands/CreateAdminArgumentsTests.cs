using StudySpot.Commands;

namespace StudySpot.Tests.Commands;

[TestFixture]
[Category("Unit")]
public class CreateAdminArgumentsTests
{
    [TestCase("create-admin")]
    [TestCase("Create-Admin")]
    [TestCase("--create-admin")]
    [TestCase("create-admin=true")]
    [TestCase("create-admn")]
    [TestCase("seed")]
    [TestCase("--urls", "http://localhost:5000", "create-admin")]
    public void IsRequested_ForACommandOrItsMisspelling_IsTrue(params string[] args)
        => Assert.That(CreateAdminCommand.IsRequested(args), Is.True);

    // What the server, the test host and the Entity Framework tools pass.
    [TestCase]
    [TestCase("--urls=http://localhost:5000")]
    [TestCase("--urls", "http://localhost:5000")]
    [TestCase("--environment=Development", "--contentRoot=C:\\app")]
    [TestCase("--applicationName", "StudySpot")]
    [TestCase("/environment", "Development")]
    [TestCase("urls=http://localhost:5000")]
    public void IsRequested_ForTheSettingsOfANormalStart_IsFalse(params string[] args)
        => Assert.That(CreateAdminCommand.IsRequested(args), Is.False);

    // These end before the application is built, so the real entry point can be called without a database.
    [TestCase("create-admin", "--password", "Typed-Passw0rd")]
    [TestCase("create-admin", "admin@example.test", "Typed-Passw0rd")]
    [TestCase("create-admin", "-p")]
    [TestCase("--create-admin")]
    [TestCase("create-admn")]
    public void TheApplication_RejectsOtherArgumentsWithoutRepeatingThem(params string[] args)
    {
        var errors = Console.Error;
        using var written = new StringWriter();
        Console.SetError(written);

        try
        {
            var exitCode = typeof(Program).Assembly.EntryPoint!.Invoke(null, new object[] { args });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(exitCode, Is.EqualTo(CreateAdminCommand.CannotRun));
                Assert.That(written.ToString().Trim(), Is.EqualTo(CreateAdminCommand.Usage));
            }
        }
        finally
        {
            Console.SetError(errors);
        }
    }
}
