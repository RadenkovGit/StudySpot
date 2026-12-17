using StudySpot.Commands;

namespace StudySpot.Tests.Infrastructure;

// Gives the answers in the order of the questions. A null answer, or none left, means that the user cancels.
public sealed class FakeTerminal(params string?[] answers) : ITerminal
{
    private readonly Queue<string?> remaining = new(answers);

    public bool IsInteractive { get; init; } = true;

    public List<string> Questions { get; } = new();

    public List<string> Hidden { get; } = new();

    public List<string> Output { get; } = new();

    public string Text => string.Join("\n", Questions.Concat(Output));

    public string? ReadLine(string prompt) => Answer(prompt);

    public string? ReadPassword(string prompt)
    {
        Hidden.Add(prompt);

        return Answer(prompt);
    }

    public void WriteLine(string message) => Output.Add(message);

    private string? Answer(string prompt)
    {
        Questions.Add(prompt);

        return remaining.TryDequeue(out var answer) ? answer : null;
    }
}
