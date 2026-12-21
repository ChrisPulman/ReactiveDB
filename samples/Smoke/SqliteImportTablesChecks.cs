// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks automatic SQLite table migration in published applications.</summary>
internal static class SqliteImportTablesChecks
{
    /// <summary>Generated value column.</summary>
    private const string TotalColumn = "total";

    /// <summary>Imports all fixture tables and verifies counts, inferred types, and SQL results.</summary>
    /// <param name="source">Open generated-column snapshot.</param>
    /// <param name="token">Cancellation token for migration and queries.</param>
    /// <returns>Whether the migration and imported tables match the fixture.</returns>
    internal static async Task<bool> VerifyAsync(SqliteSnapshot source, CancellationToken token)
    {
        const long expectedRows = 4;
        const long expectedBatches = 4;
        const int batchRows = 1;
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, [], batchRows, token).ConfigureAwait(false);
        return result.Rows == expectedRows && result.Batches == expectedBatches && result.Atomic
            && result.Version == destination.Current.Version
            && await VerifyTypesAsync(destination, token).ConfigureAwait(false)
            && await VerifyRowsAsync(destination, token).ConfigureAwait(false)
            && await SqliteImportMetadataChecks.VerifyAsync(token).ConfigureAwait(false);
    }

    /// <summary>Checks types inferred from the imported SQLite values.</summary>
    /// <param name="database">Migration destination.</param>
    /// <param name="token">Cancellation token for queries.</param>
    /// <returns>Whether integer and text declarations were inferred.</returns>
    private static async Task<bool> VerifyTypesAsync(Database database, CancellationToken token)
    {
        var columns = await database.Current.QuerySql("DESCRIBE readings", token).ToArrayAsync(token).ConfigureAwait(false);
        return Array.Exists(columns, static row => row["column_name"] is "id" && row["column_type"] is "BIGINT")
            && Array.Exists(columns, static row => row["column_name"] is "tag" && row["column_type"] is "VARCHAR");
    }

    /// <summary>Checks rows from the rowid and composite-key fixture tables.</summary>
    /// <param name="database">Migration destination.</param>
    /// <param name="token">Cancellation token for queries.</param>
    /// <returns>Whether both imported tables contain the expected rows.</returns>
    private static async Task<bool> VerifyRowsAsync(Database database, CancellationToken token)
    {
        const int expectedCount = 2;
        const long total = 21;
        const long secondId = 2;
        var readings = await database.Current.QuerySql("SELECT id, stamp, total FROM readings ORDER BY id", token).ToArrayAsync(token).ConfigureAwait(false);
        var events = await database.Current.QuerySql("SELECT sensor, tick, total FROM events ORDER BY sensor", token).ToArrayAsync(token).ConfigureAwait(false);
        return readings.Length == expectedCount && events.Length == expectedCount
            && readings[0]["id"] is 1L && readings[0]["stamp"] is "AB:1" && readings[0][TotalColumn] is total
            && readings[1]["id"] is secondId && readings[1]["stamp"] is "XY:2" && readings[1][TotalColumn] is null
            && VerifyEvents(events);
    }

    /// <summary>Checks values from the imported composite-key table.</summary>
    /// <param name="events">Event rows ordered by sensor.</param>
    /// <returns>Whether the sensor names and total match.</returns>
    private static bool VerifyEvents(IReadOnlyDictionary<string, object?>[] events)
    {
        const long eventTotal = 10;
        return events[0]["sensor"] is "a" && events[1]["sensor"] is "b" && events[1][TotalColumn] is eventTotal;
    }
}
