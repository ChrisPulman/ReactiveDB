// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Compares spatial index queries with the sequential scan.</summary>
public sealed class SpatialIndexSqlTests
{
    /// <summary>Rows added before and after the first use of the index.</summary>
    private const int HalfCount = 200;

    /// <summary>Side of the fixture area.</summary>
    private const double Side = 100;

    /// <summary>Two tables with the same points. Only the first one has an index.</summary>
    private const string Setup =
        "CREATE TABLE a (id INTEGER PRIMARY KEY, shape GEOMETRY); CREATE TABLE b (id INTEGER PRIMARY KEY, shape GEOMETRY); CREATE INDEX a_shape ON a USING RTREE (shape)";

    /// <summary>A polygon that covers a part of the fixture area.</summary>
    private const string Area = "ST_GeomFromText('POLYGON ((10 10, 45 15, 40 60, 12 40, 10 10))')";

    /// <summary>A polygon with a hole and a separate part.</summary>
    private const string Parts = "ST_GeomFromText('MULTIPOLYGON (((0 0, 50 0, 50 50, 0 50, 0 0), (10 10, 40 10, 40 40, 10 40, 10 10)), ((70 70, 90 70, 90 90, 70 70)))')";

    /// <summary>A point inside several fixture polygons.</summary>
    private const string Position = "ST_GeomFromText('POINT (31 32)')";

    /// <summary>Points give the same rows with and without the index, for both argument orders.</summary>
    /// <param name="predicate">Spatial predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"ST_Intersects(shape, {Area})")]
    [Arguments($"ST_Intersects({Area}, shape)")]
    [Arguments($"ST_Within(shape, {Area})")]
    [Arguments($"ST_Contains({Area}, shape)")]
    [Arguments($"ST_Within(t.shape, {Parts}) AND id > 100")]
    [Arguments($"id < 300 AND ST_Contains({Parts}, shape) AND shape IS NOT NULL")]
    [Arguments($"ST_Within(shape, {Parts}) AND ST_Within(shape, {Area})")]
    [Arguments($"ST_Within(shape, {Area}) AND ST_Within(shape, {Parts})")]
    [Arguments("ST_Intersects(shape, ST_GeomFromText('POINT (3 4)'))")]
    [Arguments("ST_Intersects(shape, ST_Point(3, 4))")]
    public async Task PointsMatchTheSequentialScan(string predicate)
    {
        var database = await CreateAsync(Point);
        await MatchAsync(database.Current, predicate, SpatialScan);
    }

    /// <summary>Surfaces give the same rows with and without the index.</summary>
    /// <param name="predicate">Spatial predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"ST_Intersects(shape, {Position})")]
    [Arguments($"ST_Contains(shape, {Position})")]
    [Arguments($"ST_Within({Position}, shape)")]
    public async Task SurfacesMatchTheSequentialScan(string predicate)
    {
        var database = await CreateAsync(Surface);
        await MatchAsync(database.Current, predicate, SpatialScan);
    }

    /// <summary>A constant without an envelope gives no rows.</summary>
    /// <param name="predicate">Spatial predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ST_Intersects(shape, ST_GeomFromText('POINT EMPTY'))")]
    [Arguments("ST_Within(shape, ST_GeomFromText('POLYGON EMPTY'))")]
    public async Task EmptyConstantsGiveNoRows(string predicate)
    {
        var database = await CreateAsync(Point);
        await Assert.That(await PlanAsync(database.Current, Query("a", predicate))).IsEqualTo(SpatialScan);
        await Assert.That(await ReadAsync(database.Current, Query("a", predicate))).IsEqualTo(await ReadAsync(database.Current, Query("b", predicate)));
        await Assert.That(await ReadAsync(database.Current, Query("a", predicate))).IsEmpty();
    }

    /// <summary>Filters that the index cannot answer use the sequential scan with the same rows.</summary>
    /// <param name="predicate">Filter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"ST_Intersects(shape, {Area}) OR id = 3")]
    [Arguments($"ST_Intersects(shape, {Area}) AND id + 1 > 5")]
    [Arguments($"ST_Intersects(shape, {Area}) = true")]
    [Arguments($"NOT ST_Intersects(shape, {Area})")]
    [Arguments("ST_Intersects(shape, shape)")]
    [Arguments("ST_Intersects(shape, NULL)")]
    [Arguments("ST_X(shape) > 50")]
    [Arguments("ST_Intersects(shape, ST_Point(random(), 200))")]
    [Arguments("ST_Intersects(ST_Point(id, id), ST_Point(4, 4))")]
    [Arguments("id = 7 AND ST_X(shape) > 0")]
    [Arguments("id = 7 AND ST_AsText(shape) <> ''")]
    public async Task OtherFiltersUseTheSequentialScan(string predicate)
    {
        var database = await CreateAsync(Point);
        await MatchAsync(database.Current, predicate, SequentialScan);
    }

    /// <summary>Joins, samples, views and derived tables do not read the index directly.</summary>
    /// <param name="indexed">Query of the indexed table.</param>
    /// <param name="plain">Same query of the other table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(
        $"SELECT id FROM (SELECT * FROM a WHERE id < 50) q WHERE ST_Within(shape, {Area}) ORDER BY id",
        $"SELECT id FROM (SELECT * FROM b WHERE id < 50) q WHERE ST_Within(shape, {Area}) ORDER BY id")]
    [Arguments($"SELECT id FROM av WHERE ST_Within(shape, {Area}) ORDER BY id", $"SELECT id FROM bv WHERE ST_Within(shape, {Area}) ORDER BY id")]
    [Arguments($"SELECT id FROM ax WHERE ST_Within(shape, {Area}) ORDER BY id", $"SELECT id FROM b WHERE ST_Within(shape, {Area}) ORDER BY id")]
    [Arguments("SELECT range FROM range(3) WHERE ST_X(ST_Point(range, 0)) > 1", "SELECT 2")]
    [Arguments($"SELECT shape FROM aw WHERE ST_Within(id, {Area}) ORDER BY shape", $"SELECT shape FROM bw WHERE ST_Within(id, {Area}) ORDER BY shape")]
    [Arguments($"SELECT a.id FROM a JOIN b ON a.id = b.id WHERE ST_Within(a.shape, {Area}) ORDER BY a.id", $"SELECT b.id FROM b WHERE ST_Within(shape, {Area}) ORDER BY id")]
    [Arguments("SELECT count(*) FROM a WHERE ST_Within(shape, (SELECT shape FROM b WHERE id = -1))", "SELECT 0")]
    public async Task OtherSourcesKeepTheirRows(string indexed, string plain)
    {
        var database = await CreateAsync(Point);
        await SetupAsync(
            database,
            "CREATE VIEW ax AS SELECT * FROM a; CREATE VIEW av AS SELECT * FROM a WHERE id < 90; CREATE VIEW bv AS SELECT * FROM b WHERE id < 90; "
            + "CREATE VIEW aw(shape, id) AS SELECT * FROM a; CREATE VIEW bw(shape, id) AS SELECT * FROM b");
        await Assert.That(await ReadAsync(database.Current, indexed)).IsEqualTo(await ReadAsync(database.Current, plain));
    }

    /// <summary>Quoted column names use the index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedColumnsUseTheIndex()
    {
        const string query = "SELECT \"the id\" FROM q WHERE ST_Within(\"my shape\", ST_GeomFromText('POLYGON ((0 0, 9 0, 9 9, 0 9, 0 0))'))";
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        await SetupAsync(database, "CREATE TABLE q (\"the id\" INTEGER, \"my shape\" GEOMETRY)");
        await SetupAsync(database, "INSERT INTO q VALUES (1, 'POINT (1 1)'), (2, 'POINT (20 1)'); CREATE INDEX qi ON q USING RTREE (\"my shape\")");
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(SpatialScan);
        await Assert.That(await PlanAsync(database.Current, query, "scan_index")).Contains("my shape");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("1");
    }

    /// <summary>A typed table keeps its own scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedTablesKeepTheirScan()
    {
        var items = new TableDefinition<int, int>("items", static row => row).WithColumn("id", static row => row);
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.WriteAsync(async (transaction, token) => { _ = await transaction.Create(items).InsertAsync([0, 1], token); }, CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, "SELECT id FROM items WHERE ST_X(ST_Point(id, 0)) > 0")).IsEqualTo("1");
    }

    /// <summary>A view whose columns are found at run time has no table to search and keeps its rows.</summary>
    /// <param name="ordinate">Constant ordinate.</param>
    /// <param name="expected">Rows after the filter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(3, "1|2")]
    [Arguments(0, "")]
    public async Task ViewsWithDiscoveredColumnsKeepTheirRows(int ordinate, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        await SetupAsync(
            database,
            "CREATE TABLE sales (id INTEGER, kind VARCHAR, n INTEGER); INSERT INTO sales VALUES (1, 'u', 5), (2, 'u', 6), (2, 'w', 7); "
            + "CREATE VIEW pivoted AS PIVOT sales ON kind USING sum(n) GROUP BY id");
        var rows = await database.Current.QuerySql($"SELECT * FROM pivoted WHERE ST_X(ST_Point({ordinate}, 0)) > 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join('|', Array.ConvertAll(rows, static row => row["id"]))).IsEqualTo(expected);
    }

    /// <summary>A sample reads the complete table before the filter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SamplesReadTheCompleteTable()
    {
        var database = await CreateAsync(Point);
        await Assert.That(await PlanAsync(database.Current, $"SELECT id FROM a WHERE ST_Within(shape, {Area}) USING SAMPLE 5 ROWS")).IsEqualTo(SequentialScan);
    }

    /// <summary>Mixed kinds keep the same results across a conservative scan fallback and rebuild.</summary>
    /// <param name="value">Stored geometry that is outside the constant area.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LINESTRING (900 900, 901 901)")]
    [Arguments("POLYGON ((900 900, 901 900, 901 901, 900 900))")]
    public async Task MixedKindsKeepTheResults(string value)
    {
        const string query = $"SELECT id FROM a WHERE ST_Within(shape, {Area}) ORDER BY id";
        var database = await CreateAsync(Point);
        var expected = await ReadAsync(database.Current, query);
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(SpatialScan);
        _ = await database.ExecuteSqlAsync($"INSERT INTO a VALUES (9001, ST_GeomFromText('{value}'))", CancellationToken.None);
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(SequentialScan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
        _ = await database.ExecuteSqlAsync("REINDEX a_shape", CancellationToken.None);
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(SequentialScan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
        _ = await database.ExecuteSqlAsync("DELETE FROM a WHERE id = 9001", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("REINDEX a_shape", CancellationToken.None);
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(SpatialScan);
    }

    /// <summary>Every write keeps the index equal to the sequential scan, and older snapshots stay unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesAndSnapshotsStayExact()
    {
        const string predicate = $"ST_Within(shape, {Area})";
        var database = await CreateAsync(Point);
        var before = database.Current;
        var expected = await ReadAsync(before, Query("b", predicate));
        string[] writes =
        [
            "UPDATE {0} SET shape = 'POINT (20 20)' WHERE id < 40",
            "DELETE FROM {0} WHERE id BETWEEN 50 AND 90",
            "INSERT INTO {0} VALUES (5000, 'POINT (21 21)'), (5001, NULL), (5002, 'POINT EMPTY')",
            "MERGE INTO {0} USING (SELECT 5000 AS id UNION ALL SELECT 5003 AS id) s ON {0}.id = s.id WHEN MATCHED THEN UPDATE SET shape = 'POINT (99 99)' "
                + "WHEN NOT MATCHED THEN INSERT (id, shape) VALUES (s.id, 'POINT (22 22)')",
            "UPDATE {0} SET shape = 'POINT (23 23)' WHERE id > 100",
        ];
        foreach (var write in writes)
        {
            foreach (var table in new[] { "a", "b" })
            {
                _ = await database.ExecuteSqlAsync(string.Format(CultureInfo.InvariantCulture, write, table), CancellationToken.None);
            }

            await MatchAsync(database.Current, predicate, SpatialScan);
        }

        await Assert.That(await ReadAsync(before, Query("a", predicate))).IsEqualTo(expected);
        _ = await database.ExecuteBatchAsync("BEGIN; DELETE FROM a; ROLLBACK", CancellationToken.None);
        await MatchAsync(database.Current, predicate, SpatialScan);
    }

    /// <summary>Adds points, an empty point and nulls.</summary>
    /// <param name="id">Row number.</param>
    /// <returns>SQL value.</returns>
    private static string Point(int id)
    {
        const int gap = 37;
        return id % gap == 0 ? "NULL" : string.Create(CultureInfo.InvariantCulture, $"ST_Point({Ordinate(id)}, {Ordinate(-id)})");
    }

    /// <summary>Adds triangles.</summary>
    /// <param name="id">Row number.</param>
    /// <returns>SQL value.</returns>
    private static string Surface(int id)
    {
        const double width = 20;
        var (x, y) = (Ordinate(id), Ordinate(-id));
        var body = string.Create(CultureInfo.InvariantCulture, $"(({x} {y}, {x + width} {y}, {x} {y + width}, {x} {y}))");
        return int.IsEvenInteger(id) ? $"ST_GeomFromText('POLYGON {body}')" : $"ST_GeomFromText('MULTIPOLYGON ({body})')";
    }

    /// <summary>Creates a rounded ordinate.</summary>
    /// <param name="seed">Sequence position.</param>
    /// <returns>Ordinate in the fixture area.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Ordinate(int seed) => Math.Round(Next(seed) * Side, 1);

    /// <summary>Creates the fixture tables. Half of the rows precede the first use of the index.</summary>
    /// <param name="value">Creates the geometry of a row.</param>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync(Func<int, string> value)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        await SetupAsync(database, Setup);
        foreach (var first in new[] { 1, HalfCount + 1 })
        {
            var rows = new string[HalfCount];
            for (var index = 0; index < rows.Length; index++)
            {
                rows[index] = string.Create(CultureInfo.InvariantCulture, $"({first + index}, {value(first + index)})");
            }

            _ = await database.ExecuteSqlAsync($"INSERT INTO a VALUES {string.Join(", ", rows)}", CancellationToken.None);
            _ = await ReadAsync(database.Current, Query("a", $"ST_Intersects(shape, {Position})"));
        }

        _ = await database.ExecuteSqlAsync("INSERT INTO b SELECT * FROM a", CancellationToken.None);
        return database;
    }

    /// <summary>Creates the test query.</summary>
    /// <param name="table">Table name.</param>
    /// <param name="predicate">Filter.</param>
    /// <returns>SQL text.</returns>
    private static string Query(string table, string predicate) => $"SELECT id FROM {table} t WHERE {predicate} ORDER BY id";

    /// <summary>Checks the access path and the rows.</summary>
    /// <param name="snapshot">Snapshot.</param>
    /// <param name="predicate">Filter.</param>
    /// <param name="scan">Expected access path of the indexed table.</param>
    /// <returns>Completion.</returns>
    private static async Task MatchAsync(DatabaseSnapshot snapshot, string predicate, string scan)
    {
        await Assert.That(await PlanAsync(snapshot, Query("a", predicate))).IsEqualTo(scan);
        await Assert.That(await PlanAsync(snapshot, Query("b", predicate))).IsEqualTo(SequentialScan);
        await Assert.That(await ReadAsync(snapshot, Query("a", predicate))).IsEqualTo(await ReadAsync(snapshot, Query("b", predicate)));
    }
}
