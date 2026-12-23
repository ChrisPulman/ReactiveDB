// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks bundled zone metadata and durable temporal SQL under Native AOT.</summary>
internal static class ZoneMetadataChecks
{
    /// <summary>Persists local and zoned timestamps and verifies them after reopening.</summary>
    /// <returns>Completion of temporal persistence verification.</returns>
    internal static async Task VerifyAsync()
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-zone-metadata-");
        var token = CancellationToken.None;
        try
        {
            var path = Path.Combine(directory.FullName, "temporal.dbrx");
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE zone_values (id INTEGER PRIMARY KEY, local_time TIMESTAMP, instant TIMESTAMPTZ)", token).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync(
                    "INSERT INTO zone_values VALUES (1, TIMESTAMP '2025-07-01 12:00:00', "
                    + "timezone('America/New_York', TIMESTAMP '2025-07-01 12:00:00'))",
                    token).ConfigureAwait(false);
                await RequireTemporalAsync(file.Current).ConfigureAwait(false);
                await file.CheckpointAsync(token).ConfigureAwait(false);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
            await RequireTemporalAsync(reopened.Current).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the pinned database version and named-zone conversion without host zone dependencies.</summary>
    /// <param name="snapshot">Captured temporal table.</param>
    /// <returns>Completion of metadata and value verification.</returns>
    /// <exception cref="InvalidOperationException">The zone version or persisted timestamps are incorrect.</exception>
    private static async Task RequireTemporalAsync(DatabaseSnapshot snapshot)
    {
        const string query = "SELECT timezone_version() AS version, "
            + "local_time = TIMESTAMP '2025-07-01 12:00:00' AS local_ok, "
            + "instant = TIMESTAMPTZ '2025-07-01 16:00:00+00' AS instant_ok, "
            + "timezone('America/New_York', instant) = local_time AS roundtrip_ok FROM zone_values";
        var row = await snapshot.QuerySql(query, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["version"] is not "2025b" || row["local_ok"] is not true
            || row["instant_ok"] is not true || row["roundtrip_ok"] is not true)
        {
            throw new InvalidOperationException("Zone metadata or durable temporal SQL smoke failed.");
        }
    }
}
