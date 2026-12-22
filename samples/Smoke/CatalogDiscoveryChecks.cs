// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks catalog discovery and runtime metadata in published applications.</summary>
internal static class CatalogDiscoveryChecks
{
    /// <summary>Verifies discovery for an attached in-memory catalog and runtime identification.</summary>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>A task that completes when metadata matches the connection.</returns>
    /// <exception cref="InvalidOperationException">Catalog metadata is inconsistent.</exception>
    internal static async Task RunAsync(CancellationToken token)
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS smoke_attached", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE smoke_attached.catalog_items (id INTEGER)", token).ConfigureAwait(false);
        var databases = await connection.QuerySql("PRAGMA database_list", token).ToArrayAsync(token).ConfigureAwait(false);
        if (databases.Length != 2
            || !Array.Exists(databases, static row => row["name"] is "reactivedb" && row["file"] is null)
            || !Array.Exists(databases, static row => row["name"] is "smoke_attached" && row["file"] is null)
            || Array.Exists(databases, static row => !row.ContainsKey("seq") || row["seq"] is null)
            || Equals(databases[0]["seq"], databases[1]["seq"]))
        {
            throw new InvalidOperationException("PRAGMA database_list metadata failed.");
        }

        var tables = await connection.QuerySql("SELECT * FROM pragma_show_tables_expanded()", token).ToArrayAsync(token).ConfigureAwait(false);
        if (!Array.Exists(tables, static row => row["database"] is "smoke_attached" && row["schema"] is "main" && row["name"] is "catalog_items"))
        {
            throw new InvalidOperationException("Expanded table discovery failed.");
        }

        await IdentityAsync(connection, token).ConfigureAwait(false);
    }

    /// <summary>Checks platform and build metadata.</summary>
    /// <param name="connection">Catalog connection.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">Runtime information is inconsistent.</exception>
    private static async Task IdentityAsync(DatabaseConnection connection, CancellationToken token)
    {
        var platform = await connection.QuerySql("PRAGMA platform", token).SingleAsync(token).ConfigureAwait(false);
        var version = await connection.QuerySql("PRAGMA version", token).SingleAsync(token).ConfigureAwait(false);
        if (platform["platform"] is not string runtime || runtime != RuntimeInformation.RuntimeIdentifier
            || version["platform"] is not string versionRuntime || versionRuntime != runtime
            || version["library_version"] is not string libraryVersion || string.IsNullOrWhiteSpace(libraryVersion)
            || !version.ContainsKey("source_id"))
        {
            throw new InvalidOperationException("Runtime platform and version metadata failed.");
        }
    }
}
