// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Executable OPTIMIZER acceptance criteria from TechnicalSpecification.md section 16.11.</summary>
public sealed class OptimizerConformanceTests
{
    /// <summary>Plan field name column.</summary>
    private const string ExplainKey = "explain_key";

    /// <summary>Plan field value column.</summary>
    private const string ExplainValue = "explain_value";

    /// <summary>Statistics version field.</summary>
    private const string StatisticsVersion = "statistics_version";

    /// <summary>Scan label field.</summary>
    private const string ScanField = "scan";

    /// <summary>Unindexed scan label.</summary>
    private const string Sequential = "sequential";

    /// <summary>Lookup scan label.</summary>
    private const string Lookup = "lookup index";

    /// <summary>Exact candidate count field.</summary>
    private const string CandidateRows = "scan_candidate_rows";

    /// <summary>Scan estimate source field.</summary>
    private const string EstimateSource = "scan_estimate_source";

    /// <summary>Measured source rows field.</summary>
    private const string SourceRows = "source_rows";

    /// <summary>Measured output rows field.</summary>
    private const string ActualRows = "actual_rows";

    /// <summary>Indexed residual query from OPTIMIZER-04.</summary>
    private const string ResidualQuery = "SELECT id FROM opt_i WHERE k=7 AND v>10 ORDER BY id";

    /// <summary>Statistics query from OPTIMIZER-06.</summary>
    private const string CountQuery = "SELECT COUNT(*) AS n FROM opt_i WHERE k=7";

    /// <summary>Snapshot query from OPTIMIZER-12.</summary>
    private const string SnapshotQuery = "SELECT id FROM opt_i WHERE k=7 ORDER BY id";

    /// <summary>OPTIMIZER-01: binding precedes elimination and explanation never evaluates expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindingPrecedesElimination()
    {
        var database = new Database();
        var token = CancellationToken.None;
        await Assert.That(async () => await database.Current.QuerySql("EXPLAIN SELECT missing FROM (VALUES (1)) t(x) WHERE FALSE", token).ToArrayAsync(token))
            .Throws<ArgumentException>();
        var plan = await database.Current.QuerySql("EXPLAIN SELECT 1 / 0 FROM range(10)", token).ToArrayAsync(token);
        await Assert.That(Value(plan, "projection")).IsEqualTo("1 / 0");
        await Assert.That(Has(plan, ActualRows)).IsFalse();
    }

    /// <summary>OPTIMIZER-02: NOT IN with a NULL member rejects every row through every access path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullLogicSurvivesAccessPaths()
    {
        var token = CancellationToken.None;
        var database = new Database();
        var values = await database.Current.QuerySql("SELECT x FROM (VALUES (1),(2),(NULL)) t(x) WHERE x NOT IN (1,NULL)", token).ToArrayAsync(token);
        await Assert.That(values).IsEmpty();

        _ = await database.ExecuteSqlAsync("CREATE TABLE opt_n(id INT PRIMARY KEY, x INT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO opt_n VALUES (1,1),(2,2),(3,NULL)", token);
        var reference = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE INDEX opt_nx ON opt_n(x)", token);
        foreach (var (predicate, expected) in new[] { ("x NOT IN (1,NULL)", string.Empty), ("x IN (1,NULL)", "1"), ("x IN (NULL)", string.Empty), ("x = 2 AND x IS NOT NULL", "2") })
        {
            var sql = $"SELECT id FROM opt_n WHERE {predicate} ORDER BY id";
            var indexed = await Ids(database.Current, sql);
            await Assert.That(indexed).IsEqualTo(expected);
            await Assert.That(indexed).IsEqualTo(await Ids(reference, sql));
        }
    }

    /// <summary>OPTIMIZER-03: outer join null extension survives a WHERE predicate on the nullable side.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OuterJoinPreservesNullExtension()
    {
        var token = CancellationToken.None;
        var snapshot = new Database().Current;
        const string join = "SELECT a.x,b.y FROM (VALUES (1),(2)) a(x) LEFT JOIN (VALUES (1)) b(y) ON a.x=b.y";
        var all = await snapshot.QuerySql($"{join} ORDER BY a.x", token).ToArrayAsync(token);
        await Assert.That(Render(all)).IsEqualTo("1,1|2,NULL");
        var missing = await snapshot.QuerySql($"{join} WHERE b.y IS NULL ORDER BY a.x", token).ToArrayAsync(token);
        await Assert.That(Render(missing)).IsEqualTo("2,NULL");
    }

    /// <summary>OPTIMIZER-04: an index narrows candidates while the residual predicate stays exact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndexResidualsRemainExact()
    {
        var database = await CreateAsync(index: false);
        var token = CancellationToken.None;
        var sequential = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE INDEX opt_k ON opt_i(k)", token);
        var lookup = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE UNIQUE INDEX opt_v ON opt_i(v)", token);
        foreach (var (snapshot, sql, scan) in new[]
        {
            (sequential, ResidualQuery, Sequential),
            (lookup, ResidualQuery, Lookup),
            (database.Current, "SELECT id FROM opt_i WHERE k=7 AND v=20 ORDER BY id", "unique index"),
            (database.Current, "SELECT id FROM opt_i WHERE id=2 AND k=7 AND v>10 ORDER BY id", "primary index"),
            (database.Current, "SELECT id FROM opt_i WHERE k IN (7) AND v>10 ORDER BY id", "lookup index IN"),
        })
        {
            await Assert.That(await Ids(snapshot, sql)).IsEqualTo("2");
            await Assert.That(Value(await Plan(snapshot, sql), ScanField)).IsEqualTo(scan);
        }

        var plan = await Plan(lookup, ResidualQuery);
        await Assert.That(Value(plan, CandidateRows)).IsEqualTo("2");
        await Assert.That(Value(plan, "scan_index")).IsEqualTo("opt_k (k)");
        await Assert.That(Value(plan, "scan_residual")).IsEqualTo("v>10");
        await Assert.That(Value(plan, "scan_considered")).IsEqualTo("lookup index opt_k (k): 2");
    }

    /// <summary>OPTIMIZER-05: top N honors offset and LIMIT 0 reads no source row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TopNRespectsOffset()
    {
        var token = CancellationToken.None;
        var snapshot = new Database().Current;
        const string source = "SELECT x FROM (VALUES (4),(1),(3),(2)) t(x) ORDER BY x";
        var page = await snapshot.QuerySql($"{source} LIMIT 2 OFFSET 1", token).ToArrayAsync(token);
        var full = await snapshot.QuerySql(source, token).ToArrayAsync(token);
        var descending = await snapshot.QuerySql("SELECT x FROM (VALUES (4),(1),(3),(2)) t(x) ORDER BY x DESC LIMIT 2 OFFSET 1", token).ToArrayAsync(token);
        await Assert.That(Render(page)).IsEqualTo("2|3");
        await Assert.That(Render(full)).IsEqualTo("1|2|3|4");
        await Assert.That(Render(descending)).IsEqualTo("3|2");
        await Assert.That(await snapshot.QuerySql($"{source} LIMIT 0", token).ToArrayAsync(token)).IsEmpty();
        var measured = await snapshot.QuerySql("EXPLAIN ANALYZE SELECT i FROM range(1000000) t(i) ORDER BY i DESC LIMIT 0", token).ToArrayAsync(token);
        await Assert.That(Value(measured, SourceRows)).IsEqualTo("0");
        await Assert.That(Value(measured, ActualRows)).IsEqualTo("0");
    }

    /// <summary>OPTIMIZER-06: statistics alter estimates, never answers, and cancellation keeps the published version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StatisticsAlterEstimatesOnly()
    {
        var database = await CreateAsync(index: true);
        var token = CancellationToken.None;
        var before = await Plan(database.Current, CountQuery);
        await Assert.That(Value(before, StatisticsVersion)).IsEqualTo("none");
        await Assert.That(Value(before, EstimateSource)).IsEqualTo("exact");
        await Assert.That(await Count(database.Current)).IsEqualTo("2");

        await Assert.That(await database.ExecuteSqlAsync("ANALYZE opt_i", token)).IsEqualTo(0L);
        var after = await Plan(database.Current, CountQuery);
        var version = long.Parse((string)Value(after, StatisticsVersion)!, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(Value(after, EstimateSource)).IsEqualTo("statistics");
        await Assert.That(Value(after, "statistics_fresh")).IsEqualTo("True");
        await Assert.That(Value(after, CandidateRows)).IsEqualTo("2");
        await Assert.That(await Count(database.Current)).IsEqualTo("2");

        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await database.ExecuteSqlAsync("ANALYZE opt_i", canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(Value(await Plan(database.Current, CountQuery), StatisticsVersion)).IsEqualTo(Text(version));

        _ = await database.ExecuteSqlAsync("ANALYZE", token);
        var next = long.Parse((string)Value(await Plan(database.Current, CountQuery), StatisticsVersion)!, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(next).IsGreaterThan(version);

        _ = await database.ExecuteSqlAsync("INSERT INTO opt_i VALUES (4,7,40)", token);
        var stale = await Plan(database.Current, CountQuery);
        await Assert.That(Value(stale, "statistics_fresh")).IsEqualTo("False");
        await Assert.That(Value(stale, CandidateRows)).IsEqualTo("3");
        await Assert.That(await Count(database.Current)).IsEqualTo("3");
    }

    /// <summary>OPTIMIZER-09: an empty global aggregate still emits its identity row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAggregateState()
    {
        var token = CancellationToken.None;
        var database = new Database();
        foreach (var workers in (string[])["1", "4"])
        {
            _ = await database.ExecuteSqlAsync($"SET aggregate_workers = {workers}", token);
            var rows = await database.Current.QuerySql("SELECT COUNT(*) AS c,SUM(x) AS s FROM (SELECT 1 AS x WHERE FALSE) t", token).ToArrayAsync(token);
            await Assert.That(Render(rows)).IsEqualTo("0,NULL");
        }
    }

    /// <summary>OPTIMIZER-10: EXPLAIN ANALYZE measures one execution; EXPLAIN records no runtime rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RuntimeExplanationExecutesOnce()
    {
        var token = CancellationToken.None;
        var database = await CreateAsync(index: true);
        var analyzed = await database.Current.QuerySql("EXPLAIN ANALYZE SELECT COUNT(*) FROM range(100)", token).ToArrayAsync(token);
        await Assert.That(Value(analyzed, "aggregate")).IsEqualTo("True");
        await Assert.That(Value(analyzed, ActualRows)).IsEqualTo("1");
        await Assert.That(Value(analyzed, SourceRows)).IsEqualTo("100");

        var table = await database.Current.QuerySql("EXPLAIN ANALYZE SELECT COUNT(*) FROM opt_i", token).ToArrayAsync(token);
        await Assert.That(Value(table, SourceRows)).IsEqualTo("3");
        var filtered = await database.Current.QuerySql($"EXPLAIN ANALYZE {ResidualQuery}", token).ToArrayAsync(token);
        await Assert.That(Value(filtered, SourceRows)).IsEqualTo("2");
        await Assert.That(Value(filtered, ActualRows)).IsEqualTo("1");

        var plain = await database.Current.QuerySql("EXPLAIN SELECT COUNT(*) FROM range(100)", token).ToArrayAsync(token);
        await Assert.That(Has(plain, SourceRows) || Has(plain, ActualRows) || Has(plain, "elapsed_ms")).IsFalse();
    }

    /// <summary>OPTIMIZER-12: a query bound to a captured snapshot ignores later index and row versions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotCorrectnessSurvivesPlanReuse()
    {
        var database = await CreateAsync(index: true);
        var token = CancellationToken.None;
        var captured = database.Current.QuerySql(SnapshotQuery, token);
        _ = await database.ExecuteSqlAsync("UPDATE opt_i SET k = 8 WHERE id = 1", token);
        var current = database.Current.QuerySql(SnapshotQuery, token);
        await Assert.That(Render(await captured.ToArrayAsync(token))).IsEqualTo("1|2");
        await Assert.That(Render(await current.ToArrayAsync(token))).IsEqualTo("2");
    }

    /// <summary>Selects the most selective of several usable indexes and reports the alternatives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChoosesSmallestCandidateSet()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE opt_s(id INT PRIMARY KEY, a INT, b INT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO opt_s SELECT i, i % 2, i % 50 FROM range(200) t(i)", token);
        var reference = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE INDEX opt_sa ON opt_s(a)", token);
        _ = await database.ExecuteSqlAsync("CREATE INDEX opt_sb ON opt_s(b)", token);
        const string sql = "SELECT id FROM opt_s WHERE a = 1 AND b = 7 ORDER BY id";
        var plan = await Plan(database.Current, sql);
        await Assert.That(Value(plan, "scan_index")).IsEqualTo("opt_sb (b)");
        await Assert.That(Value(plan, CandidateRows)).IsEqualTo("4");
        await Assert.That(Value(plan, "scan_residual")).IsEqualTo("a = 1");
        var considered = Array.ConvertAll(Array.FindAll(plan, static row => Equals(row[ExplainKey], "scan_considered")), static row => row[ExplainValue]);
        await Assert.That(string.Join("|", considered)).IsEqualTo("lookup index opt_sa (a): 100|lookup index opt_sb (b): 4");
        await Assert.That(await Ids(database.Current, sql)).IsEqualTo(await Ids(reference, sql));
    }

    /// <summary>Creates the OPTIMIZER-04 fixture.</summary>
    /// <param name="index">Whether to create the lookup index.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync(bool index)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE opt_i(id INT PRIMARY KEY,k INT,v INT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO opt_i VALUES (1,7,10),(2,7,20),(3,NULL,30)", token);
        if (index)
        {
            _ = await database.ExecuteSqlAsync("CREATE INDEX opt_k ON opt_i(k)", token);
        }

        return database;
    }

    /// <summary>Counts the OPTIMIZER-06 predicate.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <returns>Matching rows.</returns>
    private static async Task<string> Count(DatabaseSnapshot snapshot) =>
        Render(await snapshot.QuerySql(CountQuery, CancellationToken.None).ToArrayAsync());

    /// <summary>Reads the id column.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Rendered identifiers in result order.</returns>
    private static async Task<string> Ids(DatabaseSnapshot snapshot, string sql) =>
        Render(await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync());

    /// <summary>Renders rows as comma-separated values joined by vertical bars.</summary>
    /// <param name="rows">Result rows.</param>
    /// <returns>Invariant text with NULL for missing values.</returns>
    private static string Render(Row[] rows)
    {
        var text = new System.Text.StringBuilder();
        foreach (var row in rows)
        {
            _ = text.Append(text.Length == 0 ? string.Empty : "|");
            var separator = string.Empty;
            foreach (var value in row.Values)
            {
                _ = text.Append(separator).Append(value is null ? "NULL" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
                separator = ",";
            }
        }

        return text.ToString();
    }

    /// <summary>Explains a query.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Plan rows.</returns>
    private static async Task<Row[]> Plan(DatabaseSnapshot snapshot, string sql) =>
        await snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None).ToArrayAsync();

    /// <summary>Formats an invariant integer.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Checks whether a plan contains a field.</summary>
    /// <param name="plan">Plan rows.</param>
    /// <param name="key">Field name.</param>
    /// <returns>Whether the field is present.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Has(Row[] plan, string key) => Array.Exists(plan, row => Equals(row[ExplainKey], key));

    /// <summary>Finds the first value of a plan field.</summary>
    /// <param name="plan">Plan rows.</param>
    /// <param name="key">Field name.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidOperationException">The field is missing.</exception>
    private static object? Value(Row[] plan, string key) =>
        Array.Find(plan, row => Equals(row[ExplainKey], key)) is { } row ? row[ExplainValue] : throw new InvalidOperationException($"Missing EXPLAIN field: {key}");
}
