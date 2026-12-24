// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks null-bound keyset SQL through provider-free live adapters in Native AOT.</summary>
internal static class LiveScanSeekChecks
{
    /// <summary>Requested source table.</summary>
    private const string TableName = "items";

    /// <summary>Requested source schema.</summary>
    private const string SchemaName = "main";

    /// <summary>Nullable ordering field.</summary>
    private const string StatusColumn = "status";

    /// <summary>Public adapters exercised without installed providers.</summary>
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

    /// <summary>Checks null-low AFTER and null-high BEFORE bounds with no provider parameters.</summary>
    /// <returns>Whether actual commands retain dialect quoting and exclusive null-bound predicates.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        foreach (var adapter in Enum.GetValues<Adapter>())
        {
            if (!await CheckAsync(adapter).ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Executes a single nullable-key bound through a public adapter.</summary>
    /// <param name="adapter">Selected live adapter.</param>
    /// <returns>Whether provider rows and generated SQL agree with the smoke fixture.</returns>
    private static async Task<bool> CheckAsync(Adapter adapter)
    {
        var connection = new SqliteLiveProjectionChecks.ProjectionConnection { StatusOnly = true };
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan
        {
            Columns = [StatusColumn],
            OrderBy = [new(StatusColumn, false)],
            After = adapter == Adapter.PostgreSql ? null : [null],
            Before = adapter == Adapter.PostgreSql ? [DBNull.Value] : null,
        };
        var rows = await Read(database, adapter, options).ToArrayAsync().ConfigureAwait(false);
        return rows is [{ Count: 1 } row] && row[StatusColumn] is "ready" && connection.LastCommand == Expected(adapter);
    }

    /// <summary>Dispatches to each independent public live scan entry point.</summary>
    /// <param name="database">Provider-free relational database.</param>
    /// <param name="adapter">Selected adapter.</param>
    /// <param name="options">Null-bound structured scan request.</param>
    /// <returns>Provider fixture rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Read(RelationalDatabase database, Adapter adapter, RelationalScan options) => adapter switch
    {
        Adapter.Sqlite => SqliteLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        Adapter.PostgreSql => PostgreSqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        Adapter.MySql => MySqlLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
        _ => SqlServerLive.ScanAsync(database, TableName, SchemaName, options, CancellationToken.None),
    };

    /// <summary>Formats an independent expected command for one nullable ordering column.</summary>
    /// <param name="adapter">Selected adapter.</param>
    /// <returns>Expected quoted command without bound-value placeholders.</returns>
    private static string Expected(Adapter adapter) => adapter switch
    {
        Adapter.MySql => "SELECT `main`.`items`.`status` FROM `main`.`items` WHERE (`main`.`items`.`status` IS NOT NULL) ORDER BY `main`.`items`.`status` ASC",
        Adapter.SqlServer => "SELECT [main].[items].[status] FROM [main].[items] WHERE ([main].[items].[status] IS NOT NULL) ORDER BY [main].[items].[status] ASC",
        _ => """SELECT "main"."items"."status" FROM "main"."items" WHERE ("main"."items"."status" IS NOT NULL) ORDER BY "main"."items"."status" ASC""",
    };
}
#endif
