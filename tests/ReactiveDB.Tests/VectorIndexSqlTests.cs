// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using static ReactiveDB.Tests.IndexMethodTestHelpers;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks approximate vector queries against the exact scan.</summary>
public sealed class VectorIndexSqlTests
{
    /// <summary>Rows in the recall fixture.</summary>
    private const int RowCount = 500;

    /// <summary>Components of each fixture vector.</summary>
    private const int Dimension = 16;

    /// <summary>Independent recall queries.</summary>
    private const int QueryCount = 25;

    /// <summary>Declared recall of the fixture index.</summary>
    private const double DeclaredRecall = 0.95;

    /// <summary>Four vectors, two of them equal, and a null.</summary>
    private const string Small =
        "CREATE TABLE v (id INTEGER PRIMARY KEY, e FLOAT[3]); INSERT INTO v VALUES (4, [1, 0, 0]), (2, [0, 1, 0]), (3, [0, 0, 1]), (1, [1, 0, 0]), (5, NULL); ";

    /// <summary>Suffix that accepts an approximate result.</summary>
    private const string Approximate = " APPROXIMATE";

    /// <summary>Reads the calibrated state of the fixture index.</summary>
    private const string Measurement = "SELECT concat(status, ' ', entry_count, ' ', declared_recall, ' ', measured_recall, ' ', search_breadth) FROM reactivedb_index_methods()";

    /// <summary>The index reaches its declared recall against the exact scan and repeats the results after a reopen.</summary>
    /// <param name="metric">Index metric.</param>
    /// <param name="function">Distance function.</param>
    /// <param name="direction">Sort direction.</param>
    /// <param name="neighbors">Requested rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel(nameof(RecallReachesTheDeclaredValue))]
    [Arguments("l2", "array_distance", "", 10)]
    [Arguments("l2", "array_distance", "", 60)]
    [Arguments("cosine", "array_cosine_distance", "ASC", 10)]
    [Arguments("cosine", "array_cosine_similarity", "DESC", 10)]
    [Arguments("inner_product", "array_inner_product", "DESC NULLS LAST", 10)]
    [Arguments("inner_product", "array_negative_inner_product", "", 10)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RecallReachesTheDeclaredValue(string metric, string function, string direction, int neighbors) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        string measurement;
        List<string> found;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE v (id INTEGER PRIMARY KEY, e FLOAT[{Dimension}])", token);
            var rows = new string[RowCount];
            for (var index = 0; index < rows.Length; index++)
            {
                rows[index] = $"({index + 1}, {Vector(index + 1)})";
            }

            _ = await database.ExecuteSqlAsync($"INSERT INTO v VALUES {string.Join(", ", rows)}", token);
            var recall = DeclaredRecall.ToString(CultureInfo.InvariantCulture);
            _ = await database.ExecuteSqlAsync($"CREATE INDEX vi ON v USING HNSW (e) WITH (metric = '{metric}', ef_search = 8, recall = {recall})", token);
            measurement = await ReadAsync(database.Current, Measurement);
            found = await SearchAsync(database.Current, (function, direction, neighbors), Approximate);
            var exact = await SearchAsync(database.Current, (function, direction, neighbors), string.Empty);
            var hits = 0;
            for (var index = 0; index < found.Count; index++)
            {
                var expected = exact[index].Split(',');
                hits += Array.FindAll(found[index].Split(','), id => Array.IndexOf(expected, id) >= 0).Length;
            }

            await Assert.That((double)hits / (QueryCount * neighbors)).IsGreaterThanOrEqualTo(DeclaredRecall);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(replayed.Current, "SELECT status FROM reactivedb_index_methods()")).IsEqualTo("built on first use");
            await Assert.That(await SearchAsync(replayed.Current, (function, direction, neighbors), Approximate)).IsEquivalentTo(found);
            await Assert.That(await ReadAsync(replayed.Current, Measurement)).IsEqualTo(measurement);
            await replayed.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await SearchAsync(reopened.Current, (function, direction, neighbors), Approximate)).IsEquivalentTo(found);
        await Assert.That(await ReadAsync(reopened.Current, Measurement)).IsEqualTo(measurement);
    });

    /// <summary>The planner uses the index only when the query asks for an approximate result and the index can answer it.</summary>
    /// <param name="query">Query.</param>
    /// <param name="scan">Expected access path.</param>
    /// <param name="expected">Expected identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0] LIMIT 2 APPROXIMATE", VectorScan, "1,4")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0]::FLOAT[3] LIMIT 2 APPROXIMATE", VectorScan, "1,4")]
    [Arguments("SELECT id FROM v ORDER BY v.e <-> [1, 0, 0], id DESC LIMIT 2 APPROXIMATE", VectorScan, "4,1")]
    [Arguments("SELECT id, e <-> [1, 0, 0] AS d FROM v ORDER BY d LIMIT 1 APPROXIMATE", VectorScan, "1")]
    [Arguments("SELECT id, id AS other FROM v ORDER BY list_distance([1, 0, 0], e) ASC NULLS LAST LIMIT 1 APPROXIMATE OFFSET 1", VectorScan, "4")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0] LIMIT 4 APPROXIMATE", VectorScan, "1,4,2,3")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0], id LIMIT 2", SequentialScan, "1,4")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0], id LIMIT 5 APPROXIMATE", SequentialScan, "1,4,2,3,5")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0], id LIMIT 0 APPROXIMATE", SequentialScan, "")]
    [Arguments("SELECT id FROM v WHERE id > 1 ORDER BY e <-> [1, 0, 0], id LIMIT 2 APPROXIMATE", SequentialScan, "4,2")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0] DESC NULLS LAST, id LIMIT 2 APPROXIMATE", SequentialScan, "2,3")]
    [Arguments("SELECT id FROM v ORDER BY e <-> [1, 0, 0] NULLS FIRST, id LIMIT 2 APPROXIMATE", SequentialScan, "5,1")]
    [Arguments("SELECT id FROM v ORDER BY e <=> [1, 0, 0], id LIMIT 2 APPROXIMATE", SequentialScan, "1,4")]
    [Arguments("SELECT id FROM v ORDER BY id LIMIT 2 APPROXIMATE", SequentialScan, "1,2")]
    [Arguments("SELECT id FROM v ORDER BY abs(id) LIMIT 2 APPROXIMATE", SequentialScan, "1,2")]
    [Arguments("SELECT id FROM v ORDER BY array_distance(e, e), id LIMIT 2 APPROXIMATE", SequentialScan, "1,2")]
    [Arguments("SELECT id FROM v ORDER BY array_distance(e, NULL), id LIMIT 2 APPROXIMATE", SequentialScan, "1,2")]
    [Arguments("SELECT id, e <-> [1, 0, 0] AS d, row_number() OVER (ORDER BY id) AS n FROM v ORDER BY d, id LIMIT 2 APPROXIMATE", SequentialScan, "1,4")]
    [Arguments("SELECT count(*) AS n FROM v ORDER BY n LIMIT 2 APPROXIMATE", SequentialScan, "5")]
    [Arguments("SELECT id FROM v ORDER BY id LIMIT ALL APPROXIMATE", SequentialScan, "1,2,3,4,5")]
    [Arguments("SELECT id, [id, 0, 0]::FLOAT[3] AS e FROM v ORDER BY e <-> [5, 0, 0], id LIMIT 2 APPROXIMATE", SequentialScan, "5,4")]
    [Arguments("SELECT * REPLACE ([id, 0, 0]::FLOAT[3] AS E) FROM v ORDER BY array_distance([5, 0, 0], e), id LIMIT 2 APPROXIMATE", SequentialScan, "5,4")]
    [Arguments("SELECT id, [id, 0, 0]::FLOAT[3] AS e, e <-> [1, 0, 0] AS d FROM v ORDER BY d, id LIMIT 2 APPROXIMATE", VectorScan, "1,4")]
    public async Task PlannerFollowsTheRequest(string query, string scan, string expected)
    {
        var database = new Database();
        await SetupAsync(database, $"{Small}CREATE INDEX vi ON v USING HNSW (e)");
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(scan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(expected);
    }

    /// <summary>A plan names the index and its declared and measured recall.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PlanShowsTheIndex()
    {
        const string query = "SELECT id FROM v ORDER BY e <-> [1, 0, 0] LIMIT 2 APPROXIMATE";
        var database = new Database();
        await SetupAsync(database, Small);
        await Assert.That(await PlanAsync(database.Current, query, "approximate")).IsEqualTo("False");
        await SetupAsync(database, "CREATE INDEX other ON v USING HNSW (e) WITH (metric = 'cosine'); CREATE INDEX vi ON v USING HNSW (e) WITH (recall = 0.5)");
        await Assert.That(await PlanAsync(database.Current, query, "scan_index")).IsEqualTo("vi (e)");
        await Assert.That(await PlanAsync(database.Current, query, "approximate")).IsEqualTo("True");
        await Assert.That(await PlanAsync(database.Current, query, "declared_recall")).IsEqualTo("0.5");
        await Assert.That(await PlanAsync(database.Current, query, "measured_recall")).IsEqualTo("1");
        await Assert.That(await PlanAsync(database.Current, query, "search_breadth")).IsEqualTo("64");
    }

    /// <summary>Query vectors that the index cannot rank are rejected.</summary>
    /// <param name="metric">Index metric.</param>
    /// <param name="term">Distance.</param>
    /// <param name="message">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("l2", "array_distance(e, [1, 0])", "requires 3 components, but the vector has 2")]
    [Arguments("l2", "array_distance(e, [1, NULL, 0])", "requires finite single-precision components")]
    [Arguments("l2", "array_distance(e, [1e300, 0, 0])", "requires finite single-precision components")]
    [Arguments("cosine", "array_cosine_distance(e, [0, 0, 0])", "does not accept a zero vector")]
    public async Task InvalidQueryVectorsAreRejected(string metric, string term, string message)
    {
        var database = new Database();
        await SetupAsync(database, $"{Small}CREATE INDEX vi ON v USING HNSW (e) WITH (metric = '{metric}')");
        var error = await Assert.That(async () => await ReadAsync(database.Current, $"SELECT id FROM v ORDER BY {term} LIMIT 1 APPROXIMATE")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("'vi'").And.Contains(message);
    }

    /// <summary>Stored vectors that the index cannot rank are rejected without changing the table.</summary>
    /// <param name="metric">Index metric.</param>
    /// <param name="value">Stored value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("l2", "[1, 2]")]
    [Arguments("l2", "[1, NULL, 2]")]
    [Arguments("cosine", "[0, 0, 0]")]
    public async Task InvalidStoredVectorsAreRejected(string metric, string value)
    {
        var database = new Database();
        await SetupAsync(database, $"{Small}CREATE INDEX vi ON v USING HNSW (e) WITH (metric = '{metric}')");
        _ = await Assert.That(async () => await database.ExecuteSqlAsync($"INSERT INTO v VALUES (9, {value})", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM v")).IsEqualTo("5");
    }

    /// <summary>Writes, rollback and older snapshots keep near rows correct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesAndSnapshotsStayCorrect()
    {
        const string query = "SELECT id FROM v ORDER BY e <-> [1, 0, 0] LIMIT 2 APPROXIMATE";
        var database = new Database();
        await SetupAsync(database, $"{Small}CREATE INDEX vi ON v USING HNSW (e)");
        var before = database.Current;
        await SetupAsync(database, "UPDATE v SET e = [0, 0, 5] WHERE id = 1; INSERT INTO v VALUES (6, [1, 0.1, 0])");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("4,6");
        await SetupAsync(database, "DELETE FROM v WHERE id = 4");
        await Assert.That(await PlanAsync(database.Current, query)).IsEqualTo(VectorScan);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("6,2");
        await SetupAsync(
            database,
            "MERGE INTO v USING (SELECT 2 AS id UNION ALL SELECT 7 AS id) s ON v.id = s.id WHEN MATCHED THEN UPDATE SET e = [1, 0, 0] WHEN NOT MATCHED THEN INSERT (id, e) VALUES (s.id, [1, 0, 0])");
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("2,7");
        await Assert.That(await ReadAsync(before, query)).IsEqualTo("1,4");
        _ = await database.ExecuteBatchAsync("BEGIN; DELETE FROM v WHERE id = 2; ROLLBACK", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("2,7");
        await Assert.That(await ReadAsync(database.Current, "SELECT id FROM v ORDER BY e <-> [1, 0, 0] LIMIT 5 APPROXIMATE")).IsEqualTo("2,7,6,3,1");
    }

    /// <summary>Rows written after the build are ranked with the metric of the index.</summary>
    /// <param name="metric">Index metric.</param>
    /// <param name="term">Distance.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("cosine", "e <=> [1, 0, 0]")]
    [Arguments("inner_product", "array_negative_inner_product(e, [1, 0, 0])")]
    public async Task LaterRowsUseTheMetric(string metric, string term)
    {
        var database = new Database();
        await SetupAsync(database, $"{Small}CREATE INDEX vi ON v USING HNSW (e) WITH (metric = '{metric}'); DELETE FROM v WHERE id < 3; INSERT INTO v VALUES (8, [7, 0, 0]), (9, [-1, 0, 0])");
        var query = $"SELECT id FROM v ORDER BY {term} LIMIT 5";
        await Assert.That(await PlanAsync(database.Current, $"SELECT id FROM v ORDER BY {term} LIMIT 2 APPROXIMATE")).IsEqualTo(VectorScan);
        var found = await ReadAsync(database.Current, $"SELECT id FROM v ORDER BY {term}, id LIMIT 2 APPROXIMATE");
        await Assert.That(await ReadAsync(database.Current, $"{query} APPROXIMATE")).StartsWith(metric == "cosine" ? "4,8" : "8,4");
        await Assert.That(found).IsEqualTo(metric == "cosine" ? "4,8" : "8,4");
    }

    /// <summary>Tables without a declared key and tables with a composite key return equal vectors in a stable order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualVectorsFollowTheRowIdentity()
    {
        var database = new Database();
        await SetupAsync(
            database,
            "CREATE TABLE k (n INTEGER, e DOUBLE[2]); INSERT INTO k VALUES (3, [1, 1]), (1, [1, 1]), (2, [1, 1]); CREATE INDEX ki ON k USING HNSW (e); "
            + "CREATE TABLE c (n INTEGER, m VARCHAR, e REAL[2], PRIMARY KEY (n, m)); INSERT INTO c VALUES (2, 'a', [1, 1]), (1, 'b', [1, 1]), (1, 'a', [1, 1]); CREATE INDEX ci ON c USING HNSW (e)");
        await Assert.That(await ReadAsync(database.Current, "SELECT n FROM k ORDER BY e <-> [1, 1] LIMIT 3 APPROXIMATE")).IsEqualTo("3,1,2");
        await Assert.That(await ReadAsync(database.Current, "SELECT concat(n, m) FROM c ORDER BY e <-> [1, 1] LIMIT 3 APPROXIMATE")).IsEqualTo("1a,1b,2a");
    }

    /// <summary>Clustered, repeated and wide vectors reach the declared recall against the exact scan.</summary>
    /// <param name="type">Element type.</param>
    /// <param name="dimension">Vector components.</param>
    /// <param name="clusters">Number of centers, which skews the distances.</param>
    /// <param name="distinct">Number of different vectors.</param>
    /// <returns>Completion.</returns>
    [Test]
    [NotInParallel(nameof(RecallReachesTheDeclaredValue))]
    [Arguments("FLOAT", 3, 4, 900)]
    [Arguments("DOUBLE", 48, 9, 600)]
    [Arguments("FLOAT", 8, 2, 120)]
    public async Task RecallCoversSkewAndDuplicates(string type, int dimension, int clusters, int distinct)
    {
        const int count = 900;
        const int neighbors = 10;
        const double spread = 0.05;
        var database = new Database();
        var rows = new string[count];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = $"({index + 1}, {Clustered(index % distinct)})";
        }

        await SetupAsync(
            database,
            $"CREATE TABLE v (id INTEGER PRIMARY KEY, e {type}[{dimension}]); INSERT INTO v VALUES {string.Join(", ", rows)}; CREATE INDEX vi ON v USING HNSW (e) WITH (ef_search = 8)");
        var hits = 0;
        for (var query = 1; query <= QueryCount; query++)
        {
            var select = $"SELECT e <-> {Clustered(-query)} AS d FROM v ORDER BY d LIMIT {neighbors}";
            await Assert.That(await PlanAsync(database.Current, $"{select} APPROXIMATE")).IsEqualTo(VectorScan);
            var exact = (await ReadAsync(database.Current, select)).Split(',');
            var limit = double.Parse(exact[^1], CultureInfo.InvariantCulture);
            var found = (await ReadAsync(database.Current, $"{select} APPROXIMATE")).Split(',');
            await Assert.That(found.Length).IsEqualTo(neighbors);
            hits += Array.FindAll(found, distance => double.Parse(distance, CultureInfo.InvariantCulture) <= limit).Length;
        }

        await Assert.That((double)hits / (QueryCount * neighbors)).IsGreaterThanOrEqualTo(DeclaredRecall);

        string Clustered(int seed)
        {
            var components = new string[dimension];
            for (var index = 0; index < components.Length; index++)
            {
                var center = Next((Math.Abs(seed) % clusters * dimension) + index);
                components[index] = (center + (spread * Next((seed * dimension) + index + count))).ToString("F5", CultureInfo.InvariantCulture);
            }

            return $"[{string.Join(", ", components)}]";
        }
    }

    /// <summary>Runs the recall queries.</summary>
    /// <param name="snapshot">Snapshot.</param>
    /// <param name="query">Distance function, sort direction and requested rows.</param>
    /// <param name="mode">Suffix after LIMIT.</param>
    /// <returns>Identifiers for each query.</returns>
    private static async Task<List<string>> SearchAsync(DatabaseSnapshot snapshot, (string Function, string Direction, int Neighbors) query, string mode)
    {
        var results = new List<string>();
        for (var index = 1; index <= QueryCount; index++)
        {
            results.Add(await ReadAsync(snapshot, $"SELECT id FROM v ORDER BY {query.Function}(e, {Vector(-index)}) {query.Direction} LIMIT {query.Neighbors}{mode}"));
        }

        return results;
    }

    /// <summary>Creates a repeatable vector.</summary>
    /// <param name="seed">Vector number.</param>
    /// <returns>SQL list.</returns>
    private static string Vector(int seed)
    {
        const double center = 0.5;
        var components = new string[Dimension];
        for (var index = 0; index < components.Length; index++)
        {
            components[index] = (Next((seed * Dimension) + index) - center).ToString("F5", CultureInfo.InvariantCulture);
        }

        return $"[{string.Join(", ", components)}]";
    }
}
