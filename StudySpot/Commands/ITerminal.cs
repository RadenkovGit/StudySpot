namespace StudySpot.Commands;

// The console as a command uses it, so the tests can type the answers.
public interface ITerminal
{
    // False when the input or the output is redirected to a file or another program.
    bool IsInteractive { get; }

    // Both return null when the user cancels.
    string? ReadLine(string prompt);

    string? ReadPassword(string prompt);

    void WriteLine(string message);
}
