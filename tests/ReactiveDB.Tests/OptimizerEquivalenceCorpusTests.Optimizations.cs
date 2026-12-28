// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Covers each documented engine optimization with seeded data and proof that only one side used it.</summary>
public sealed partial class OptimizerEquivalenceCorpusTests
{
    /// <summary>Rows of the tables with indexes and of their reference copies.</summary>
    private const int CaseRows = 1000;

    /// <summary>Queries per optimization and seed. A query that writes temporary files runs once per seed.</summary>
    private const int CaseQueries = 2;

    /// <summary>Largest seeded page or box.</summary>
    private const int MaximumFew = 12;

    /// <summary>Heading of the documented list.</summary>
    private const string ListHeading = "### Optimizations in the corpus";

    /// <summary>First ordered groups without a page.</summary>
    private const string GroupPage =
        "SELECT k, c FROM (SELECT k, c, ROW_NUMBER() OVER (ORDER BY c DESC, k) AS n FROM (SELECT k, COUNT(*) AS c FROM {t} GROUP BY k) g) w "
        + "WHERE n <= {few} ORDER BY n";

    /// <summary>Optimizations of external sources, which have their own tests.</summary>
    private static readonly string[] SourceCases = ["statistics estimates", "point projection", "partition skipping", "Parquet row group pruning", "live filter pushdown"];

    /// <summary>Idle databases by seed. A test takes one for itself, because settings belong to the database.</summary>
    private static readonly ConcurrentDictionary<int, ConcurrentBag<Database>> Idle = new();

    /// <summary>Partition values of the file fixture.</summary>
    private static readonly int[] Years = [2025, 2026];

    /// <summary>Amounts of the file fixture.</summary>
    private static readonly int[] Amounts = [10, 40, 70];

    /// <summary>Finite budget that the seeded rows exceed.</summary>
    private static readonly (string Name, string Value)[] Spilling = [("query_memory_bytes", "65536")];

    /// <summary>Finite budget that holds one window partition but not the seeded rows.</summary>
    private static readonly (string Name, string Value)[] WindowSpilling = [("query_memory_bytes", "131072")];

    /// <summary>Set operators.</summary>
    private static readonly string[] SetOperators = ["UNION", "INTERSECT", "INTERSECT ALL", "EXCEPT", "EXCEPT ALL"];

    /// <summary>Every optimization over SQL tables and series.</summary>
    private static readonly OptimizerCorpusCase[] Cases =
    [
        new("primary index", "SELECT id, k, v FROM {t} WHERE id = {id} AND v < 40") { Marker = "primary index" },
        new("unique index", "SELECT id, u FROM {t} WHERE u = {u}") { Marker = "unique index" },
        new("lookup index", "SELECT id, s FROM {t} WHERE k = {k}") { Marker = "\"scan\":\"lookup index\"" },
        new("composite index", "SELECT id FROM {t} WHERE k = {k} AND v = {v}") { Marker = "ix_kv" },
        new("list probe", "SELECT id, k FROM {t} WHERE k IN ({k}, 3, NULL)") { Marker = "lookup index IN" },
        new("partial index", "SELECT id FROM {t} WHERE b = {k} AND v IS NOT NULL") { Marker = "ix_partial" },
        new("expression index", "SELECT id FROM {t} WHERE LOWER(s) = 'ab'") { Marker = "ix_expression" },
        new("collated index", "SELECT id, s FROM {t} WHERE s COLLATE nocase = 'AB' AND id < {id}") { Marker = "collated index" },
        new("spatial index", "SELECT id FROM {g} WHERE ST_Intersects(p, ST_GeomFromText('POLYGON ((0 0, 0 {few}, {few} {few}, {few} 0, 0 0))'))") { Marker = "spatial index" },
        new("vector filter", "SELECT id, v FROM {t} WHERE v > {v}") { Marker = "\"scan, filter, projection\"" },
        new("vector computed projection", "SELECT id + v AS x, d * 2 AS y FROM {t}") { Marker = "computed projection" },
        new("vector top n", "SELECT id, s FROM {t} ORDER BY v DESC, id LIMIT {few} OFFSET 2") { Marker = "scan, top n", Ordered = true },
        new("vector sort", "SELECT id, d FROM {t} ORDER BY d, s DESC, id") { Marker = "scan, sort", Ordered = true },
        new("vector distinct", "SELECT DISTINCT k, s FROM {t} WHERE v > {v}") { Marker = "filter, distinct" },
        new("vector aggregate", "SELECT COUNT(*) AS c, SUM(v) AS s, AVG(d) AS a, MIN(b) AS l, MAX(s) AS h FROM {t}") { Marker = "scan, aggregate" },
        new("vector grouped aggregate", "SELECT k, s, COUNT(d) AS c, SUM(d) AS t, COUNT(DISTINCT v) AS n FROM {t} GROUP BY k, s") { Marker = "scan, grouped aggregate" },
        new("vector aggregate filter", "SELECT k, SUM(v) FILTER (WHERE v > {v}) AS t FROM {t} GROUP BY k") { Marker = "aggregate filter" },
        new("vector computed input", "SELECT v % 4 AS r, SUM(id + v) AS t FROM {t} GROUP BY v % 4") { Marker = "computed input" },
        new("parallel aggregate", "SELECT COUNT(*) AS c, SUM(v) AS s, AVG(b) AS a, MIN(v) AS l, MAX(id) AS h FROM {t} WHERE v > {v}")
        { Marker = "parallel aggregate", Settings = [("aggregate_workers", "4")] },
        new("integer batch join", "SELECT a.id, z.v FROM {n} a JOIN {n} z ON a.k = z.id") { Marker = "\"integer batch join\"", JoinWorkers = 1 },
        new("partitioned integer join", "SELECT a.id, z.v FROM {n} a LEFT JOIN {n} z ON a.v = z.id")
        { Marker = "partitioned integer batch join", JoinWorkers = 4, Settings = Spilling, Spills = true },
        new("packed key join", "SELECT a.id, z.s FROM {t} a FULL JOIN {t} z ON a.v = z.id") { Marker = "packed key join", Settings = Spilling, Spills = true },
        new("packed predicate join", "SELECT a.id, z.v FROM (SELECT id FROM {n} WHERE id < 5) a JOIN {n} z ON a.id + {few} > z.id")
        { Marker = "packed predicate join", Settings = Spilling, Spills = true },
        new("integer batch set", "SELECT k FROM {n} {set} SELECT v FROM {n}") { Marker = "integer batch" },
        new("integer row set", "SELECT k FROM {n} {set} SELECT v FROM {n}") { Marker = "integer row", Settings = [("buffer_max_rows", "1000000")] },
        new("budgeted set", "SELECT id FROM {n} {set} SELECT v FROM {n}") { Marker = "budgeted spill", Settings = Spilling, Spills = true },
        new("streaming concatenation", "SELECT id, v FROM {n} UNION ALL SELECT id, v FROM {n}")
        { Reference = "SELECT id, v FROM {n} CROSS JOIN range(2) c(i)", Marker = "streaming concatenation" },
        new("correlated index", "SELECT id, (SELECT MAX(z.v) FROM {n} z WHERE z.k = q.k) AS m FROM {n} q WHERE id < 20")
        { Reference = "SELECT id, (SELECT MAX(z.v) FROM {n} z WHERE z.k + 0 = q.k) AS m FROM {n} q WHERE id < 20", ReadsFewer = true },
        new("series range", "SELECT i FROM range(1000) r(i) WHERE i BETWEEN {v} AND {id}")
        { Reference = "SELECT i FROM range(1000) r(i) WHERE i + 0 BETWEEN {v} AND {id}", ReadsFewer = true },
        new("series reduction", "SELECT SUM(i) AS s, COUNT(*) AS c, MIN(i) AS l, MAX(i) AS h FROM range(1000) r(i) WHERE i BETWEEN {few} AND 500")
        { Reference = "SELECT SUM(i) AS s, COUNT(*) AS c, MIN(i) AS l, MAX(i) AS h FROM range(1000) r(i) WHERE i + 0 BETWEEN {few} AND 500", ReadsFewer = true },
        new("bounded top n", "SELECT id, v FROM {t} ORDER BY ABS(v), id LIMIT {few}")
        { Reference = "SELECT id, v FROM (SELECT id, v, ROW_NUMBER() OVER (ORDER BY ABS(v), id) AS n FROM {t}) w WHERE n <= {few} ORDER BY n", Marker = "\"limit\":{few}", Ordered = true },
        new("grouped top n", "SELECT k, COUNT(*) AS c FROM {t} GROUP BY k ORDER BY c DESC, k LIMIT {few}")
        { Reference = GroupPage, Marker = "\"limit\":{few}", Ordered = true },
        new("empty page", "SELECT id FROM {t} ORDER BY id LIMIT 0")
        { Reference = "SELECT id FROM {t} WHERE id < 0 ORDER BY id", ReadsFewer = true, Ordered = true },
        new("external sort", "SELECT id, s FROM {t} ORDER BY s DESC, v, id") { Marker = "spill-capable", Settings = Spilling, Spills = true, Ordered = true },
        new("grouping spill", "SELECT id, SUM(v) AS s FROM {n} GROUP BY id") { Settings = Spilling, Spills = true },
        new("distinct spill", "SELECT DISTINCT id, v FROM {n}") { Settings = Spilling, Spills = true },
        new("integer window spill", "SELECT id, SUM(v) OVER (PARTITION BY id % 100 ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS s FROM {n}")
        { Marker = "integer-batch-spill", Settings = WindowSpilling, Spills = true },
        new("window partition spill", "SELECT id, ROW_NUMBER() OVER (PARTITION BY id % 100 ORDER BY k, id) AS n FROM {n}")
        { Marker = "partition-spill", Settings = WindowSpilling, Spills = true },
        new("recursion spill", "WITH RECURSIVE r(n) AS (SELECT 1 UNION SELECT n + 1 FROM r WHERE n < 900) SELECT n FROM r")
        { Marker = "packed-batch-spill", Settings = Spilling, Spills = true },
    ];

    /// <summary>Lists the case names.</summary>
    /// <returns>Names in declaration order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> CaseNames() => Array.ConvertAll(Cases, static item => item.Name);

    /// <summary>The optimized and the reference plan return the same typed result, and only one uses the optimization.</summary>
    /// <param name="name">Optimization.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(CaseNames))]
    public async Task OptimizationMatchesReference(string name)
    {
        var item = Array.Find(Cases, item => item.Name == name)!;
        foreach (var seed in Seeds)
        {
            var database = await RentAsync(seed);
            var random = new OptimizerCorpusGenerator(seed + Array.IndexOf(Cases, item));
            for (var query = 0; query < (item.Spills ? 1 : CaseQueries); query++)
            {
                await CompareCaseAsync(database, item, random, seed);
            }

            Return(seed, database);
        }
    }

    /// <summary>Statistics change the estimates of a plan and never its result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StatisticsEstimatesMatchReference()
    {
        foreach (var seed in Seeds)
        {
            var random = new OptimizerCorpusGenerator(seed);
            var database = await CreateTablesAsync(seed);
            _ = await database.ExecuteSqlAsync("ANALYZE ix", CancellationToken.None);
            var constant = Integer(random.Next(UniformKeys));
            var (mismatch, plan, reference) = await OptimizerCorpus.CompareAsync(
                database,
                $"seed={seed} case=statistics estimates",
                new($"SELECT id FROM ix WHERE k = {constant} AND v > 0"),
                new($"SELECT id FROM rf WHERE k = {constant} AND v > 0"),
                false);
            await Assert.That(mismatch).IsNull();
            await Assert.That(plan).Contains("\"scan_estimate_source\":\"statistics\"");
            await Assert.That(reference).DoesNotContain("\"scan_estimate_source\":\"statistics\"");
        }
    }

    /// <summary>A point projection returns the row of the general plan. EXPLAIN always binds the general plan, so the binder proves the path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PointProjectionMatchesReference()
    {
        foreach (var seed in Seeds)
        {
            var random = new OptimizerCorpusGenerator(seed);
            var database = await RentAsync(seed);
            for (var query = 0; query < QueriesPerSeed; query++)
            {
                var id = Integer(random.Next(CaseRows + UniformValues));
                var optimized = $"SELECT id, v, s FROM ix WHERE id = {id}";
                var reference = $"SELECT id, v, s FROM rf WHERE id = {id}";
                var (mismatch, _, _) = await OptimizerCorpus.CompareAsync(database, $"seed={seed} case=point projection", new(optimized), new(reference), true);
                await Assert.That(mismatch).IsNull();
                await Assert.That(SqlPointProjection.Bind(database.Current, optimized, CancellationToken.None) is null).IsFalse();
                await Assert.That(SqlPointProjection.Bind(database.Current, reference, CancellationToken.None) is null).IsTrue();
            }

            Return(seed, database);
        }
    }

    /// <summary>Skipped partition files never change the result of a seeded predicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartitionSkippingMatchesReference()
    {
        using var files = await PartitionedFiles.CreateAsync();
        foreach (var seed in Seeds)
        {
            var random = new OptimizerCorpusGenerator(seed);
            var predicate = $"year = {random.Pick(Years)} AND amount >= {random.Pick(Amounts)}";
            var optimized = $"SELECT id, amount, region FROM {PartitionedFiles.Reader} WHERE {predicate}";
            var actual = await files.QueryAsync(optimized);
            var expected = await files.TableAsync($"SELECT id, amount, region FROM t WHERE {predicate}");
            await Assert.That($"{seed}: {string.Join('|', actual.Order(StringComparer.Ordinal))}").IsEqualTo($"{seed}: {string.Join('|', expected.Order(StringComparer.Ordinal))}");
            await Assert.That(await files.OpenedAsync(optimized)).IsNotEqualTo(PartitionedFiles.All);
        }
    }

    /// <summary>Skipped Parquet row groups never change the result of a seeded predicate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RowGroupPruningMatchesReference()
    {
        const int count = 64;
        using var root = new TransferRoot();
        var rows = new IReadOnlyDictionary<string, object?>[count];
        for (var index = 0; index < count; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["x"] = index };
        }

        await using (var output = File.Create(root.Combine("groups.parquet")))
        {
            _ = await Parquet.WriteAsync(
                rows.ToAsyncEnumerable(),
                new Dictionary<string, Type> { ["x"] = typeof(int) },
                output,
                new ParquetWriteOptions { RowGroupSize = MaximumFew },
                CancellationToken.None);
        }

        foreach (var seed in Seeds)
        {
            var sql = $"SELECT x FROM read_parquet('groups.parquet') WHERE x >= {Integer(MaximumFew + new OptimizerCorpusGenerator(seed).Next(count))}";
            var (pruned, skipped) = await ReadGroupsAsync(root, sql, true);
            var (complete, none) = await ReadGroupsAsync(root, sql, false);
            await Assert.That((seed, sql, pruned)).IsEqualTo((seed, sql, complete));
            await Assert.That(skipped).IsGreaterThan(0);
            await Assert.That(none).IsEqualTo(0);
        }
    }

    /// <summary>A filter that a live reader ignores or applies gives the same result as a table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiveFilterPushdownMatchesReference()
    {
        foreach (var seed in Seeds)
        {
            var random = new OptimizerCorpusGenerator(seed);
            var database = await RentAsync(seed);
            var pushed = 0;
            var function = RelationalSqlTable.Create([new("id", typeof(int)), new("v", typeof(int))], (scan, token) =>
            {
                pushed += scan.Filters.Count;
                return database.Current.QuerySql("SELECT id, v FROM rf", token);
            });
            await using var connection = new DatabaseConnection(database);
            await connection.RegisterLiveDatabaseAsync("source", new([new("items", function)]), CancellationToken.None);
            _ = await connection.ExecuteSqlAsync("ATTACH 'live:source' AS remote (READ_ONLY)", CancellationToken.None);
            var filter = $"id < {Integer(random.Next(CaseRows))} AND v > 0";
            var actual = await connection.QuerySql($"SELECT id, v FROM remote.items WHERE {filter}", CancellationToken.None).ToArrayAsync();
            var expected = await connection.QuerySql($"SELECT id, v FROM rf WHERE {filter}", CancellationToken.None).ToArrayAsync();
            await Assert.That(pushed).IsGreaterThan(0);
            await Assert.That((seed, Render(actual))).IsEqualTo((seed, Render(expected)));
            Return(seed, database);
        }
    }

    /// <summary>A mismatch names the seed, both statements, both results and both structured plans.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MismatchMessageReproducesTheFailure()
    {
        const int seed = 11;
        var database = await RentAsync(seed);
        const string optimized = "SELECT id FROM ix WHERE id = 1";
        const string reference = "SELECT id FROM rf WHERE id = 2";
        var (mismatch, plan, referencePlan) = await OptimizerCorpus.CompareAsync(database, $"seed={seed} case=deliberate", new(optimized), new(reference), false);
        var lines = mismatch!.Split(Environment.NewLine);
        await Assert.That(lines).IsEquivalentTo(
            [
                "seed=11 case=deliberate",
                $"optimized SQL: {optimized}",
                "optimized result: id=1:Int32;",
                $"optimized plan: {plan}",
                $"reference SQL: {reference}",
                "reference result: id=2:Int32;",
                $"reference plan: {referencePlan}",
            ]);
        await Assert.That(SqlExplainJsonFixture.Violations(plan)).IsEmpty();
        await Assert.That(SqlExplainJsonFixture.Violations(referencePlan)).IsEmpty();
        await Assert.That(plan).Contains("primary index");
        await Assert.That(referencePlan).Contains("sequential");

        var (failure, broken, _) = await OptimizerCorpus.CompareAsync(database, "seed=11", new("SELECT missing FROM ix"), new(reference), false);
        await Assert.That(failure).Contains("optimized result: !ArgumentException");
        await Assert.That(broken).IsEqualTo("!ArgumentException");
        Return(seed, database);
    }

    /// <summary>The documented list names exactly the optimizations that the corpus runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DocumentedOptimizationsMatchTheCorpus()
    {
        var guide = SqlExplainJsonFixture.Resource("query-optimization.md").ReplaceLineEndings("\n");
        var section = guide[guide.IndexOf(ListHeading, StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", StringComparison.Ordinal)];
        var documented = new List<string>();
        foreach (var line in section.Split('\n'))
        {
            if (line.StartsWith("| ", StringComparison.Ordinal) && !line.StartsWith("| Optimization", StringComparison.Ordinal) && !line.StartsWith("| ---", StringComparison.Ordinal))
            {
                documented.Add(line.Split('|')[1].Trim());
            }
        }

        await Assert.That(documented).IsEquivalentTo([.. CaseNames(), .. SourceCases]);
    }

    /// <summary>Compares one seeded query and checks the evidence of the optimization.</summary>
    /// <param name="database">Seeded tables.</param>
    /// <param name="item">Optimization.</param>
    /// <param name="random">Seeded generator.</param>
    /// <param name="seed">Corpus seed.</param>
    /// <returns>Comparison completion.</returns>
    private static async Task CompareCaseAsync(Database database, OptimizerCorpusCase item, OptimizerCorpusGenerator random, int seed)
    {
        var id = random.Next(CaseRows);
        (string Name, string Value)[] constants =
        [
            ("{id}", Integer(id)),
            ("{u}", Integer((id * UniqueStride) + UniqueOrigin)),
            ("{k}", Integer(random.Next(UniformKeys))),
            ("{v}", Integer(random.Next(UniformValues) - Half)),
            ("{few}", Integer(random.Next(MaximumFew) + 1)),
            ("{set}", random.Pick(SetOperators)),
        ];
        var optimized = new OptimizerCorpusQuery(Fill(item.Optimized, "ix", constants)) { JoinWorkers = item.JoinWorkers, Settings = item.Settings };
        var reference = new OptimizerCorpusQuery(Fill(item.Reference ?? item.Optimized, "rf", constants)) { Vectorized = false };
        var context = $"seed={seed} case={item.Name}";
        var (mismatch, plan, referencePlan) = await OptimizerCorpus.CompareAsync(database, context, optimized, reference, item.Ordered);
        await Assert.That(mismatch).IsNull();
        if (!item.Spills)
        {
            var scalar = optimized with { Mode = VectorExecution.Scalar, Measured = false };
            (mismatch, _, _) = await OptimizerCorpus.CompareAsync(database, $"{context} kernels=scalar", scalar, reference with { Measured = false }, item.Ordered);
            await Assert.That(mismatch).IsNull();
        }

        await Assert.That(SqlExplainJsonFixture.Violations(plan)).IsEmpty();
        await Assert.That(SqlExplainJsonFixture.Violations(referencePlan)).IsEmpty();
        if (item.Marker is { } marker)
        {
            marker = Fill(marker, "ix", constants);
            await Assert.That(plan).Contains(marker);
            await Assert.That(referencePlan).DoesNotContain(marker);
        }

        await Assert.That((context, !item.ReadsFewer || ScannedRows(plan) < ScannedRows(referencePlan))).IsEqualTo((context, true));
        await Assert.That((context, SpillBytes(plan) > 0)).IsEqualTo((context, item.Spills));
        await Assert.That(SpillBytes(referencePlan)).IsEqualTo(0L);
    }

    /// <summary>Replaces table and constant placeholders.</summary>
    /// <param name="template">Text with placeholders.</param>
    /// <param name="prefix">Prefix of the selected tables.</param>
    /// <param name="constants">Seeded constants.</param>
    /// <returns>Complete text.</returns>
    private static string Fill(string template, string prefix, (string Name, string Value)[] constants)
    {
        var text = new StringBuilder(template).Replace("{t}", prefix).Replace("{n}", $"{prefix}n").Replace("{g}", $"{prefix}g");
        foreach (var (name, value) in constants)
        {
            _ = text.Replace(name, value);
        }

        return text.ToString();
    }

    /// <summary>Adds the measured rows of all scans.</summary>
    /// <param name="plan">Structured plan.</param>
    /// <returns>Rows that the scans delivered.</returns>
    private static long ScannedRows(string plan)
    {
        var total = 0L;
        foreach (var node in JsonElement.Parse(plan).GetProperty(SqlExplainJsonFixture.Nodes).EnumerateArray())
        {
            if (node.GetProperty("operator").GetString() is "scan" or "source" && node.GetProperty("actual_rows") is { ValueKind: JsonValueKind.Number } rows)
            {
                total += rows.GetInt64();
            }
        }

        return total;
    }

    /// <summary>Reads the bytes written to temporary files.</summary>
    /// <param name="plan">Structured plan.</param>
    /// <returns>Bytes, or zero without a budget.</returns>
    private static long SpillBytes(string plan)
    {
        var bytes = JsonElement.Parse(plan).GetProperty("execution").GetProperty("spill_bytes_written");
        return bytes.ValueKind == JsonValueKind.Null ? 0 : bytes.GetInt64();
    }

    /// <summary>Reads a Parquet query with or without row group pruning.</summary>
    /// <param name="root">Granted directory.</param>
    /// <param name="sql">File query.</param>
    /// <param name="enabled">Whether groups may be skipped.</param>
    /// <returns>Rendered rows and the number of skipped groups.</returns>
    private static async Task<(string Rows, int Skipped)> ReadGroupsAsync(TransferRoot root, string sql, bool enabled)
    {
        var skipped = 0;
        var options = new FileQueryOptions(0) { ParquetScan = new ParquetScanOptions { EnableRowGroupPruning = enabled, RowGroupVisited = (_, skip) => skipped += skip ? 1 : 0 } };
        var rows = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync();
        return (Render(rows), skipped);
    }

    /// <summary>Renders rows in order.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Rendered text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Render(IReadOnlyDictionary<string, object?>[] rows) =>
        string.Join('|', Array.ConvertAll(rows, static row => string.Join(',', row.Values)));

    /// <summary>Takes an idle database or creates one.</summary>
    /// <param name="seed">Corpus seed.</param>
    /// <returns>Database that no other test uses.</returns>
    private static async Task<Database> RentAsync(int seed) => Idle.TryGetValue(seed, out var idle) && idle.TryTake(out var database) ? database : await CreateTablesAsync(seed);

    /// <summary>Gives back a database with unchanged tables and settings. A failed test keeps its database.</summary>
    /// <param name="seed">Corpus seed.</param>
    /// <param name="database">Database to reuse.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void Return(int seed, Database database) => Idle.GetOrAdd(seed, static _ => []).Add(database);

    /// <summary>Creates indexed tables with the prefix <c>ix</c> and reference tables with the prefix <c>rf</c>.</summary>
    /// <param name="seed">Corpus seed.</param>
    /// <returns>Database with equal rows on both sides.</returns>
    private static async Task<Database> CreateTablesAsync(int seed)
    {
        var random = new OptimizerCorpusGenerator(seed);
        var rows = new StringBuilder();
        var points = new StringBuilder();
        for (var id = 0; id < CaseRows; id++)
        {
            var separator = id == 0 ? string.Empty : ", ";
            var k = Nullable(random, DefaultNullPercent, random.Next(UniformKeys));
            var v = Nullable(random, DefaultNullPercent, random.Next(UniformValues) - Half);
            var d = random.Chance(DefaultNullPercent) ? "NULL" : $"{Integer(random.Next(UniformValues))}.25";
            var s = random.Chance(TextNullPercent) ? "NULL" : $"'{random.Pick(["ab", "AB", "b", string.Empty])}'";
            _ = rows.Append(CultureInfo.InvariantCulture, $"{separator}({id}, {k}, {(id * UniqueStride) + UniqueOrigin}, {v}, {d}, {s}, {random.Next(UniformKeys)})");
            _ = points.Append(CultureInfo.InvariantCulture, $"{separator}({id}, 'POINT ({random.Next(UniformValues)} {random.Next(UniformValues)})')");
        }

        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("LOAD spatial", token);
        foreach (var (prefix, primary, unique) in new[] { ("ix", " PRIMARY KEY", " UNIQUE"), ("rf", string.Empty, string.Empty) })
        {
            _ = await database.ExecuteBatchAsync(
                $"CREATE TABLE {prefix} (id INTEGER{primary}, k INTEGER, u INTEGER{unique}, v INTEGER, d DOUBLE, s VARCHAR, b INTEGER); INSERT INTO {prefix} VALUES {rows}; "
                + $"CREATE TABLE {prefix}n (id INTEGER, k INTEGER, v INTEGER); INSERT INTO {prefix}n SELECT id, k, v FROM {prefix}; "
                + $"CREATE TABLE {prefix}g (id INTEGER, p GEOMETRY); INSERT INTO {prefix}g VALUES {points}",
                token);
        }

        _ = await database.ExecuteBatchAsync(
            "CREATE INDEX ix_k ON ix (k); CREATE INDEX ix_kv ON ix (k, v); CREATE INDEX ix_partial ON ix (b) WHERE v IS NOT NULL; "
            + "CREATE INDEX ix_expression ON ix (LOWER(s)); CREATE INDEX ix_collated ON ix (s COLLATE nocase); CREATE INDEX ix_spatial ON ixg USING RTREE (p)",
            token);
        return database;
    }
}
