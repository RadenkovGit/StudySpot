using StudySpot.Commands;

namespace StudySpot.Tests.Commands;

[TestFixture]
[Category("Unit")]
public class ConsoleTerminalTests
{
    private static readonly ConsoleKeyInfo Enter = new('\r', ConsoleKey.Enter, false, false, false);
    private static readonly ConsoleKeyInfo Backspace = new('\b', ConsoleKey.Backspace, false, false, false);
    private static readonly ConsoleKeyInfo Escape = new('\u001b', ConsoleKey.Escape, false, false, false);
    private static readonly ConsoleKeyInfo ControlC = new('\u0003', ConsoleKey.C, false, false, true);

    [Test]
    public void ReadKeys_ReturnsTheTypedLineWithItsCorrections()
    {
        using var echo = new StringWriter();

        var line = Read(echo, Backspace, Key('a'), Key('b'), Backspace, Key('c'), Key('@'), Enter);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(line, Is.EqualTo("ac@"));
            Assert.That(echo.ToString(), Is.EqualTo("ab\b \bc@"));
        }
    }

    [Test]
    public void ReadKeys_SkipsKeysWithoutACharacter()
    {
        var arrow = new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false);
        var tab = new ConsoleKeyInfo('\t', ConsoleKey.Tab, false, false, false);

        var line = Read(TextWriter.Null, Key('a'), arrow, tab, Key(' '), Key('b'), Enter);

        Assert.That(line, Is.EqualTo("a b"));
    }

    [Test]
    public void ReadKeys_WithEnterOnly_ReturnsAnEmptyLine()
        => Assert.That(Read(TextWriter.Null, Enter), Is.Empty);

    [Test]
    public void ReadKeys_WithEscapeOrControlC_Cancels()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read(TextWriter.Null, Key('a'), Escape), Is.Null);
            Assert.That(Read(TextWriter.Null, Key('a'), ControlC), Is.Null);
        }
    }

    private static ConsoleKeyInfo Key(char character) => new(character, ConsoleKey.None, false, false, false);

    private static string? Read(TextWriter echo, params ConsoleKeyInfo[] keys)
    {
        var typed = new Queue<ConsoleKeyInfo>(keys);

        return ConsoleTerminal.ReadKeys(typed.Dequeue, echo);
    }
}
