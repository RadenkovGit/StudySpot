using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace StudySpot.Tests.Infrastructure;

// Runs an action once, just before the first command that starts with the given text. It stands for
// another request that gets in between two steps. An action can also throw, to make that command fail.
public sealed class BeforeCommandInterceptor : DbCommandInterceptor
{
    private readonly string start;
    private Action<DbCommand>? action;

    public BeforeCommandInterceptor(string start, Action<DbCommand> action)
    {
        this.start = start;
        this.action = action;
    }

    public bool HasRun => action == null;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Run(command);

        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Run(command);

        return ValueTask.FromResult(result);
    }

    // A command of its own on the connection and in the transaction of the intercepted one.
    public static void Execute(DbCommand intercepted, string sql)
    {
        using var command = intercepted.Connection!.CreateCommand();
        command.Transaction = intercepted.Transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private void Run(DbCommand command)
    {
        if (action != null && command.CommandText.StartsWith(start, StringComparison.Ordinal))
        {
            var pending = action;
            action = null;
            pending(command);
        }
    }
}
