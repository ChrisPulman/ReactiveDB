// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks storage inspection results in published applications.</summary>
internal static class StorageInspectionChecks
{
    /// <summary>Verifies storage, database size, and metadata inspection for an in-memory database.</summary>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">An inspection result has an unexpected value or type.</exception>
    internal static async Task VerifyAsync()
    {
        const long expectedRows = 2;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE events (id INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO events VALUES (1), (2)", token).ConfigureAwait(false);

        var storage = await database.Current.QuerySql("SELECT * FROM pragma_storage_info('events', true)", token).FirstAsync().ConfigureAwait(false);
        if (storage["count"] is not expectedRows || storage["segment_info"] is not "row-store; validity=inline")
        {
            throw new InvalidOperationException("Storage inspection returned an unexpected count or segment description.");
        }

        var size = await database.Current.QuerySql("PRAGMA database_size", token).SingleAsync().ConfigureAwait(false);
        if (size["database_name"] is not "reactivedb")
        {
            throw new InvalidOperationException("Database size inspection returned an unexpected database name.");
        }

        var sizeFunction = await database.Current.QuerySql("SELECT * FROM reactivedb_database_size()", token).SingleAsync().ConfigureAwait(false);
        if (sizeFunction["memory_usage"] is not long memoryUsage || memoryUsage < 0)
        {
            throw new InvalidOperationException("Database size function returned unexpected memory usage.");
        }

        var metadata = await database.Current.QuerySql("PRAGMA metadata_info", token).SingleAsync().ConfigureAwait(false);
        if (metadata["format"] is not "Memory")
        {
            throw new InvalidOperationException("Metadata inspection returned an unexpected storage format.");
        }
    }
}
