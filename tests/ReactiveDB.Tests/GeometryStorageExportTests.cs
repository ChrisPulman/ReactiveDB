// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit geometry text in SQL COPY interchange.</summary>
public sealed class GeometryStorageExportTests
{
    /// <summary>Expected point text.</summary>
    private const string Point = "POINT (1 2)";

    /// <summary>Expected line text, including a CSV-significant comma.</summary>
    private const string Line = "LINESTRING (0 0, 3 4)";

    /// <summary>Number of fixture records.</summary>
    private const int RowCount = 3;

    /// <summary>Projected geometry text column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Round-trips WKT through CSV, JSON array and JSONL without CLR names or binary encodings.</summary>
    /// <param name="file">Output file name.</param>
    /// <param name="exportOptions">COPY TO format options.</param>
    /// <param name="importOptions">COPY FROM format options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("shapes.csv", "(FORMAT csv, HEADER true)", "(FORMAT csv, HEADER true)")]
    [Arguments("shapes.json", "(FORMAT json, ARRAY true)", "(FORMAT json)")]
    [Arguments("shapes.jsonl", "(FORMAT json)", "(FORMAT json)")]
    public async Task CopyGeometryAsWkt(string file, string exportOptions, string importOptions)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("LOAD spatial");
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, geom GEOMETRY)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, ST_Point(1,2)), (2, ST_GeomFromText('LINESTRING (0 0, 3 4)')), (3, NULL)");
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT id, geom FROM src ORDER BY id) TO '{file}' {exportOptions}")).IsEqualTo((long)RowCount);
        var content = await File.ReadAllTextAsync(root.Combine(file));
        await Assert.That(content).Contains(Point).And.Contains(Line).And.DoesNotContain("ManagedGeometry");

        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, geom GEOMETRY)");
        await Assert.That(await root.ExecuteAsync($"COPY dst FROM '{file}' {importOptions}")).IsEqualTo((long)RowCount);
        var metadata = await root.Database.Current.QuerySql("SELECT type FROM pragma_table_info('dst') WHERE name = 'geom'", CancellationToken.None).SingleAsync();
        await Assert.That(metadata["type"]).IsEqualTo("GEOMETRY");
        var rows = await root.Database.Current.QuerySql("SELECT ST_AsText(geom) AS value FROM dst ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(Point);
        await Assert.That(rows[1][ValueColumn]).IsEqualTo(Line);
        await Assert.That(rows[RowCount - 1][ValueColumn]).IsNull();
    }
}
