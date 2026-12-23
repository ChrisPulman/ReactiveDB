// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks geometry values across durable checkpoint formats.</summary>
public sealed class GeometryStorageCheckpointTests
{
    /// <summary>Restores WKT-inserted dimensions and null geometry after reopening a checkpoint.</summary>
    /// <param name="format">Checkpoint format to publish.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("legacy")]
    [Arguments("paged")]
    [Arguments("format3")]
    public async Task GeometrySurvivesCheckpoint(string format)
    {
        using var root = new TransferRoot();
        var path = root.Combine("geometry.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, geom GEOMETRY)", token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO t VALUES (1, 'POINT (-1 2)'), (2, 'POINT Z (1 -2 3)'), "
                + "(3, 'POINT M (-1 2 -3)'), (4, 'POINT ZM (-1 -2 3 -4)'), (5, NULL)", token);
            if (format == "legacy")
            {
                await database.CheckpointAsync(token);
            }
            else if (format == "paged")
            {
                await database.CheckpointPagedAsync(token);
            }
            else
            {
                await database.CheckpointFormat3Async(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await restored.ExecuteSqlAsync("LOAD spatial", token);
        var rows = await TransferRoot.RowsAsync(restored.Current, "SELECT id, ST_AsText(geom) AS wkt FROM t ORDER BY id");
        await Assert.That(rows).IsEquivalentTo(
        [
            "id=Int32:1;wkt=String:POINT (-1 2);",
            "id=Int32:2;wkt=String:POINT Z (1 -2 3);",
            "id=Int32:3;wkt=String:POINT M (-1 2 -3);",
            "id=Int32:4;wkt=String:POINT ZM (-1 -2 3 -4);",
            "id=Int32:5;wkt=null;",
        ]);
    }
}
