// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies that an index is used only for a column of the scanned table, not for a struct field or an outer column with the same name.</summary>
[System.Diagnostics.DebuggerDisplay("Index qualifier tests")]
public sealed class IndexQualifierTests
{
    /// <summary>Region that contains the first geometry.</summary>
    private const string Region = "ST_GeomFromText('POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0))')";

    /// <summary>Compares qualified references on an indexed and a plain table.</summary>
    /// <param name="sql">Query with a table placeholder.</param>
    /// <param name="scan">Access path of the indexed table.</param>
    /// <param name="expected">Rows of both tables.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM {0} WHERE s.id = 1 ORDER BY id", SequentialScan, "2,3")]
    [Arguments("SELECT id FROM {0} WHERE s.id IN (1, 2) ORDER BY id", SequentialScan, "1,2,3")]
    [Arguments("SELECT id FROM {0} WHERE s.n IS NULL AND id = 3", SequentialScan, "3")]
    [Arguments("SELECT id FROM {0} WHERE {0}.id = 1", "primary index", "1")]
    [Arguments("SELECT id FROM {0} s WHERE S.id = 1", "primary index", "1")]
    [Arguments("SELECT id FROM {0} WHERE s.n COLLATE nocase = 'a' ORDER BY id", SequentialScan, "2")]
    [Arguments("SELECT id FROM {0} x WHERE x.n COLLATE nocase = 'a' ORDER BY id", CollatedScan, "1,2")]
    [Arguments($"SELECT id FROM {{0}} WHERE ST_Intersects(s.g, {Region}) ORDER BY id", SequentialScan, "3")]
    [Arguments($"SELECT id FROM {{0}} x WHERE ST_Intersects(x.g, {Region}) ORDER BY id", SpatialScan, "1")]
    [Arguments("SELECT id FROM {0} ORDER BY s.v <-> [1, 1] LIMIT 1 APPROXIMATE", SequentialScan, "3")]
    [Arguments("SELECT id FROM {0} ORDER BY array_distance([1, 1], s.v) LIMIT 1 APPROXIMATE", SequentialScan, "3")]
    [Arguments("SELECT id FROM {0} x ORDER BY x.v <-> [1, 1] LIMIT 1 APPROXIMATE", VectorScan, "1")]
    public async Task QualifiersSelectTheColumn(string sql, string scan, string expected)
    {
        var database = await CreateAsync();
        var indexed = sql.Replace("{0}", "a", StringComparison.Ordinal);
        await Assert.That(await PlanAsync(database.Current, indexed)).IsEqualTo(scan);
        await Assert.That(await ReadAsync(database.Current, indexed)).IsEqualTo(expected);
        await Assert.That(await ReadAsync(database.Current, sql.Replace("{0}", "b", StringComparison.Ordinal))).IsEqualTo(expected);
    }

    /// <summary>Keeps every inner row when the spatial predicate reads only the outer row.</summary>
    /// <param name="table">Inner table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a")]
    [Arguments("b")]
    public async Task OuterColumnsDoNotNarrowTheInnerTable(string table)
    {
        var database = await CreateAsync();
        var sql = $"SELECT (SELECT count(*) FROM {table} WHERE ST_Intersects(o.g, {Region})) AS total, id FROM b o ORDER BY id";
        await Assert.That(await ReadAsync(database.Current, sql)).IsEqualTo("3,0,0");
    }

    /// <summary>Creates an indexed table and a plain copy whose struct fields repeat the column names.</summary>
    /// <returns>Database with tables a and b.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        foreach (var table in new[] { "a", "b" })
        {
            _ = await database.ExecuteBatchAsync(
                $$"""
                CREATE TABLE {{table}} (id INTEGER PRIMARY KEY, g GEOMETRY, v FLOAT[2], n VARCHAR, s STRUCT(id INTEGER, g GEOMETRY, v FLOAT[2], n VARCHAR));
                INSERT INTO {{table}} VALUES
                    (1, 'POINT (1 1)', [1, 1], 'a', {'id': 2, 'g': 'POINT (9 9)', 'v': [9, 9], 'n': 'z'}),
                    (2, 'POINT (5 5)', [5, 5], 'A', {'id': 1, 'g': 'POINT (5 5)', 'v': [5, 5], 'n': 'a'}),
                    (3, 'POINT (9 9)', [9, 9], 'b', {'id': 1, 'g': 'POINT (1 1)', 'v': [1, 1], 'n': NULL})
                """,
                CancellationToken.None);
        }

        _ = await database.ExecuteBatchAsync(
            "CREATE INDEX spatial_a ON a USING RTREE (g); CREATE INDEX vector_a ON a USING HNSW (v); CREATE INDEX text_a ON a (n COLLATE nocase)",
            CancellationToken.None);
        return database;
    }
}
