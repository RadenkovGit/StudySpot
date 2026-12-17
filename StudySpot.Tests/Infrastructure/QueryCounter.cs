using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace StudySpot.Tests.Infrastructure;

// Keeps the commands that read from the database. The checks of the sign-in by Identity are left out.
public sealed class QueryCounter : DbCommandInterceptor
{
    public List<string> Commands { get; } = new();

    // For code that reads the accounts itself, outside of a request.
    public bool IncludesIdentityTables { get; init; }

    public int Count => Commands.Count;

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (IncludesIdentityTables || !command.CommandText.Contains("\"AspNet", StringComparison.Ordinal))
        {
            Commands.Add(command.CommandText);
        }

        return ValueTask.FromResult(result);
    }
}
