// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using System.Data;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks structured live scans using the shared provider-free smoke fixture.</summary>
internal static class LiveScanChecks
{
    /// <summary>Requested table name.</summary>
    private const string TableName = "items";

    /// <summary>Requested schema name.</summary>
    private const string SchemaName = "main";

    /// <summary>Nullable status field.</summary>
    private const string StatusColumn = "status";

    /// <summary>First fixture identifier.</summary>
    private const long FirstId = 7L;

    /// <summary>Second fixture identifier.</summary>
    private const long SecondId = 9L;

    /// <summary>Number of rows supplied by the provider fixture.</summary>
    private const int RowCount = 2;

    /// <summary>Public live adapters exercised by this smoke check.</summary>
    private enum Adapter
    {
        /// <summary>SQLite adapter.</summary>
        Sqlite = 0,

        /// <summary>PostgreSQL adapter.</summary>
        PostgreSql = 1,

        /// <summary>MySQL adapter.</summary>
        MySql = 2,

        /// <summary>SQL Server adapter.</summary>
        SqlServer = 3,
    }

    /// <summary>Exercises dictionary and typed structured scans across every live adapter.</summary>
    /// <returns>Whether quoted SQL and projected fixture values match expectations.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        if (!await LiveMetadataChecks.VerifyAsync().ConfigureAwait(false))
        {
            return false;
        }

        foreach (var dialect in Enum.GetValues<Adapter>())
        {
            if (!await CheckAsync(dialect).ConfigureAwait(false))
            {
                return false;
            }
        }

        return await LiveScanSeekChecks.VerifyAsync().ConfigureAwait(false);
    }

    /// <summary>Checks one adapter without loading an external provider or database engine.</summary>
    /// <param name="dialect">Provider SQL dialect.</param>
    /// <returns>Whether both public scan overloads preserve values and structured SQL.</returns>
    private static async Task<bool> CheckAsync(Adapter dialect)
    {
        var connection = new SqliteLiveProjectionChecks.ProjectionConnection();
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan { Columns = ["id", StatusColumn], Filters = [new(StatusColumn, RelationalComparison.Equal, null)], OrderBy = [new("id", false)] };
        var rows = await Read(database, dialect, options).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != RowCount || !Equals(rows[0]["id"], FirstId) || !Equals(rows[1]["id"], SecondId)
            || rows[1][StatusColumn] is not null || connection.LastCommand != Expected(dialect))
        {
            return false;
        }

        var next = new SqliteLiveProjectionChecks.ProjectionConnection();
        var projected = await Project(new(() => next), dialect, options).ToArrayAsync().ConfigureAwait(false);
        return projected.Length == RowCount && projected[0] == FirstId && projected[1] == SecondId && next.LastCommand == Expected(dialect);
    }

    /// <summary>Invokes each public dictionary scan overload.</summary>
    /// <param name="database">Provider-free relational database.</param>
    /// <param name="dialect">Selected adapter.</param>
    /// <param name="options">Structured scan request.</param>
    /// <returns>Provider rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Read(RelationalDatabase database, Adapter dialect, RelationalScan options) => dialect switch
    {
        Adapter.Sqlite => SqliteLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        Adapter.PostgreSql => PostgreSqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        Adapter.MySql => MySqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        _ => SqlServerLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
    };

    /// <summary>Invokes each public typed scan overload.</summary>
    /// <param name="database">Provider-free relational database.</param>
    /// <param name="dialect">Selected adapter.</param>
    /// <param name="options">Structured scan request.</param>
    /// <returns>Projected identifiers.</returns>
    private static IAsyncEnumerable<long> Project(RelationalDatabase database, Adapter dialect, RelationalScan options)
    {
        static long Identifier(IDataRecord record) => record.GetInt64(0);
        return dialect switch
        {
            Adapter.Sqlite => SqliteLive.ScanAsync(database, TableName, SchemaName, options, Identifier, CancellationToken.None),
            Adapter.PostgreSql => PostgreSqlLive.ScanAsync(database, TableName, SchemaName, options, Identifier, CancellationToken.None),
            Adapter.MySql => MySqlLive.ScanAsync(database, TableName, SchemaName, options, Identifier, CancellationToken.None),
            _ => SqlServerLive.ScanAsync(database, TableName, SchemaName, options, Identifier, CancellationToken.None),
        };
    }

    /// <summary>Builds the independently expected identifier-quoted SQL text.</summary>
    /// <param name="dialect">Selected provider dialect.</param>
    /// <returns>Expected scan SQL.</returns>
    private static string Expected(Adapter dialect)
    {
        var table = dialect switch
        {
            Adapter.MySql => "`main`.`items`",
            Adapter.SqlServer => "[main].[items]",
            _ => "\"main\".\"items\"",
        };
        var id = dialect switch
        {
            Adapter.MySql => "`id`",
            Adapter.SqlServer => "[id]",
            _ => "\"id\"",
        };
        var status = dialect switch
        {
            Adapter.MySql => "`status`",
            Adapter.SqlServer => "[status]",
            _ => "\"status\"",
        };
        return $"SELECT {table}.{id}, {table}.{status} FROM {table} WHERE {table}.{status} IS NULL ORDER BY {table}.{id} ASC";
    }
}
#endif
