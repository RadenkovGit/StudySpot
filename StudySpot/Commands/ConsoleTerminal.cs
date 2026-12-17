using System.Text;

namespace StudySpot.Commands;

public class ConsoleTerminal : ITerminal
{
    private const char ControlC = '\u0003';

    public bool IsInteractive => !Console.IsInputRedirected && !Console.IsOutputRedirected;

    public string? ReadLine(string prompt) => Read(prompt, Console.Out);

    // Nothing of a password is shown, not even its length.
    public string? ReadPassword(string prompt) => Read(prompt, TextWriter.Null);

    public void WriteLine(string message) => Console.WriteLine(message);

    // Builds the line from single keys and writes to the echo only what may be seen.
    public static string? ReadKeys(Func<ConsoleKeyInfo> nextKey, TextWriter echo)
    {
        var text = new StringBuilder();

        while (true)
        {
            var key = nextKey();

            if (key.Key == ConsoleKey.Enter)
            {
                return text.ToString();
            }

            if (key.Key == ConsoleKey.Escape || key.KeyChar == ControlC)
            {
                return null;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0)
                {
                    text.Length--;
                    echo.Write("\b \b");
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
                echo.Write(key.KeyChar);
            }
        }
    }

    private static string? Read(string prompt, TextWriter echo)
    {
        Console.Write(prompt);

        var previous = Console.TreatControlCAsInput;
        // Ctrl+C arrives as a key, so the command can end with its own message and exit code.
        Console.TreatControlCAsInput = true;

        try
        {
            return ReadKeys(() => Console.ReadKey(intercept: true), echo);
        }
        finally
        {
            Console.TreatControlCAsInput = previous;
            Console.WriteLine();
        }
    }
}
