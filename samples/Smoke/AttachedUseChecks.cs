// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks active attached catalog and schema selection in published applications.</summary>
internal static class AttachedUseChecks
{
    /// <summary>Switches catalogs and checks unqualified writes, reads, and current database.</summary>
    /// <param name="connection">Connection with the scratch catalog attached.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether both active catalogs expose their own data and identity.</returns>
    internal static async Task<bool> VerifyAsync(DatabaseConnection connection, CancellationToken token)
    {
        const int attachedValue = 13;
        const int localValue = 7;
        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA scratch.reporting", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("USE scratch.reporting", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE readings (id INTEGER)", token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("INSERT INTO readings VALUES (13)", token).ConfigureAwait(false);
        const string query = "SELECT current_database() AS catalog, current_schema() AS schema_name, id FROM readings";
        var attached = await connection.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        _ = await connection.ExecuteSqlAsync("USE reactivedb.main", token).ConfigureAwait(false);
        var local = await connection.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        var qualified = await connection.QuerySql("SELECT id FROM scratch.reporting.readings", token).SingleAsync(token).ConfigureAwait(false);

        return attached["catalog"] is "scratch" && attached["schema_name"] is "reporting" && attached["id"] is attachedValue
            && local["catalog"] is "reactivedb" && local["schema_name"] is "main" && local["id"] is localValue
            && qualified["id"] is attachedValue;
    }
}
