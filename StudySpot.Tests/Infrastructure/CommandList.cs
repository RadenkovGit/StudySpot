using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace StudySpot.Tests.Infrastructure;

// Keeps all commands in their order. Unlike QueryCounter it also keeps the ones that change data.
public sealed class CommandList : DbCommandInterceptor
{
    public List<string> Commands { get; } = new();

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);

        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);

        return ValueTask.FromResult(result);
    }
}
