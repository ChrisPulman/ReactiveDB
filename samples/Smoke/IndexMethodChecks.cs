// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks spatial, vector and collated indexes in the Native AOT package consumer.</summary>
internal static class IndexMethodChecks
{
    /// <summary>Creates one index of each method, reopens the file and checks the access paths and the rows.</summary>
    /// <returns>Completion of the index checks.</returns>
    internal static async Task VerifyAsync()
    {
        const string spatial = "SELECT id FROM places WHERE ST_Within(shape, ST_GeomFromText('POLYGON((0 0,9 0,9 9,0 9,0 0))')) ORDER BY id";
        const string vector = "SELECT id FROM places ORDER BY e <-> [1, 0] LIMIT 2 APPROXIMATE";
        const string text = "SELECT id FROM places WHERE name COLLATE de = 'Ärger' ORDER BY id";
        var directory = Directory.CreateTempSubdirectory("reactivedb-index-methods-");
        var token = CancellationToken.None;
        try
        {
            var path = Path.Combine(directory.FullName, "indexes.dbrx");
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false))
            {
                _ = await file.ExecuteBatchAsync(
                    "CREATE TABLE places (id INTEGER PRIMARY KEY, shape GEOMETRY, e FLOAT[2], name VARCHAR); "
                    + "INSERT INTO places VALUES (1, 'POINT(1 1)', [1, 0], 'Ärger'), (2, 'POINT(20 20)', [0, 1], 'Arger'), (3, 'POINT(3 3)', [1, 0], 'x'); "
                    + "CREATE INDEX s ON places USING RTREE (shape); CREATE INDEX v ON places USING HNSW (e); CREATE INDEX c ON places (name COLLATE de)",
                    token).ConfigureAwait(false);
                await file.CheckpointAsync(token).ConfigureAwait(false);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
            _ = await reopened.ExecuteSqlAsync("LOAD spatial", token).ConfigureAwait(false);
            await RequireAsync(reopened.Current, spatial, "spatial index", "1,3").ConfigureAwait(false);
            await RequireAsync(reopened.Current, vector, "vector index", "1,3").ConfigureAwait(false);
            await RequireAsync(reopened.Current, text, "collated index", "1").ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks one query and its plan.</summary>
    /// <param name="snapshot">Reopened database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="scan">Expected access path.</param>
    /// <param name="expected">Expected identifiers.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">The plan or the rows differ.</exception>
    private static async Task RequireAsync(DatabaseSnapshot snapshot, string sql, string scan, string expected)
    {
        var token = CancellationToken.None;
        var plan = await snapshot.QuerySql($"EXPLAIN {sql}", token).ToArrayAsync(token).ConfigureAwait(false);
        var ids = new List<object?>();
        await foreach (var row in snapshot.QuerySql(sql, token).ConfigureAwait(false))
        {
            ids.Add(row["id"]);
        }

        if (!Array.Exists(plan, row => row["explain_key"] is "scan" && scan.Equals(row["explain_value"])) || string.Join(',', ids) != expected)
        {
            throw new InvalidOperationException($"The {scan} smoke check failed.");
        }
    }
}
