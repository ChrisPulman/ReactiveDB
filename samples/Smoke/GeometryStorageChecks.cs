// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks durable SQL geometry values in the Native AOT package consumer.</summary>
internal static class GeometryStorageChecks
{
    /// <summary>Checkpoints WKT-backed geometry columns and checks spatial functions after reopening.</summary>
    /// <returns>Completion of geometry storage verification.</returns>
    internal static async Task VerifyAsync()
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-geometry-storage-");
        var token = CancellationToken.None;
        try
        {
            var path = Path.Combine(directory.FullName, "geometry.dbrx");
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                _ = await file.ExecuteSqlAsync("LOAD spatial", token).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync("CREATE TABLE stored_geometry (id INTEGER PRIMARY KEY, shape GEOMETRY, payload VARIANT)", token).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync(
                    "INSERT INTO stored_geometry VALUES (1, 'POINT(1 2)', CAST('POINT(-1 2)' AS GEOMETRY)), "
                    + "(2, 'LINESTRING(0 0,3 4)', NULL), (3, NULL, NULL)",
                    token).ConfigureAwait(false);
                await file.CheckpointAsync(token).ConfigureAwait(false);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
            _ = await reopened.ExecuteSqlAsync("LOAD spatial", token).ConfigureAwait(false);
            await RequireGeometryAsync(reopened.Current).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks decoded coordinates, canonical text and a missing geometry.</summary>
    /// <param name="snapshot">Reopened geometry table.</param>
    /// <returns>Completion of spatial verification.</returns>
    /// <exception cref="InvalidOperationException">A geometry is missing, changed or no longer accepted by spatial functions.</exception>
    private static async Task RequireGeometryAsync(DatabaseSnapshot snapshot)
    {
        const int expectedRows = 3;
        const int missingPosition = 2;
        var token = CancellationToken.None;
        const string query = "SELECT ST_X(shape) AS x, ST_X(CAST(payload AS GEOMETRY)) AS vx FROM stored_geometry WHERE id = 1";
        var point = await snapshot.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        var rows = await snapshot.QuerySql("SELECT ST_AsText(shape) AS text FROM stored_geometry ORDER BY id", token).ToArrayAsync(token).ConfigureAwait(false);
        if (point["x"] is not 1D || point["vx"] is not -1D || rows.Length != expectedRows
            || rows[0]["text"] is not "POINT (1 2)" || rows[1]["text"] is not "LINESTRING (0 0, 3 4)"
            || rows[missingPosition]["text"] is not null)
        {
            throw new InvalidOperationException("Durable geometry SQL smoke failed.");
        }
    }
}
