// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks public live schema discovery through a provider-free Native AOT fixture.</summary>
internal static class LiveMetadataChecks
{
    /// <summary>First provider fixture identifier.</summary>
    private const long FirstId = 7L;

    /// <summary>Second provider fixture identifier.</summary>
    private const long SecondId = 9L;

    /// <summary>Expected number of provider rows.</summary>
    private const int RowCount = 2;

    /// <summary>Live adapters whose schema discovery is exercised.</summary>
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

    /// <summary>Streams schema discovery rows from every adapter without parameter or provider packages.</summary>
    /// <returns>Whether each public entry point executes a command and preserves provider values.</returns>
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

    /// <summary>Checks one adapter against an independent connection lifetime.</summary>
    /// <param name="adapter">Selected public adapter.</param>
    /// <returns>Whether schema discovery streams both fixture records with null normalization.</returns>
    private static async Task<bool> CheckAsync(Adapter adapter)
    {
        var connection = new SqliteLiveProjectionChecks.ProjectionConnection();
        var database = new RelationalDatabase(() => connection);
        var rows = await Schemas(database, adapter).ToArrayAsync().ConfigureAwait(false);
        return rows.Length == RowCount
            && Equals(rows[0]["ID"], FirstId)
            && Equals(rows[1]["id"], SecondId)
            && Equals(rows[0]["STATUS"], "ready")
            && rows[1]["status"] is null
            && !string.IsNullOrWhiteSpace(connection.LastCommand);
    }

    /// <summary>Dispatches schema discovery to all four public live APIs.</summary>
    /// <param name="database">Provider-free relational database.</param>
    /// <param name="adapter">Selected adapter.</param>
    /// <returns>Streaming schema discovery results.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Schemas(RelationalDatabase database, Adapter adapter) => adapter switch
    {
        Adapter.Sqlite => SqliteLive.SchemasAsync(database, CancellationToken.None),
        Adapter.PostgreSql => PostgreSqlLive.SchemasAsync(database, CancellationToken.None),
        Adapter.MySql => MySqlLive.SchemasAsync(database, CancellationToken.None),
        _ => SqlServerLive.SchemasAsync(database, CancellationToken.None),
    };
}
#endif
