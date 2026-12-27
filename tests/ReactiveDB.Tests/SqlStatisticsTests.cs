// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks ANALYZE publication, statistics-based estimates and access-path recognition.</summary>
public sealed class SqlStatisticsTests
{
    /// <summary>Plan field name column.</summary>
    private const string ExplainKey = "explain_key";

    /// <summary>Plan field value column.</summary>
    private const string ExplainValue = "explain_value";

    /// <summary>Statistics version field.</summary>
    private const string StatisticsVersion = "statistics_version";

    /// <summary>Residual filter estimate field.</summary>
    private const string FilterEstimate = "filter_estimated_rows";

    /// <summary>Scan estimate field.</summary>
    private const string ScanEstimate = "scan_estimated_rows";

    /// <summary>Scan estimate source field.</summary>
    private const string EstimateSource = "scan_estimate_source";

    /// <summary>Chosen index field.</summary>
    private const string ScanIndex = "scan_index";

    /// <summary>Unrecognized-predicate estimate.</summary>
    private const string Unknown = "unknown";

    /// <summary>Single-table analysis.</summary>
    private const string AnalyzeTable = "ANALYZE st";

    /// <summary>Unfiltered fixture query.</summary>
    private const string SelectAll = "SELECT id FROM st";

    /// <summary>Lookup index on <c>k</c>.</summary>
    private const string CreateKeyIndex = "CREATE INDEX st_k ON st(k)";

    /// <summary>Columns in the analyzed fixture.</summary>
    private const int FixtureColumns = 4;

    /// <summary>Primary key and lookup index in the analyzed fixture.</summary>
    private const int FixtureIndexes = 2;

    /// <summary>Analyzed table fixture.</summary>
    private const string CreateStats = "CREATE TABLE st(id INT PRIMARY KEY, k INT, v INT, w INT)";

    /// <summary>Accepts statement spellings, skips non-table relations and rejects invalid targets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnalyzeStatementForms()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateStats, token);
        _ = await database.ExecuteSqlAsync("CREATE VIEW st_view AS SELECT id FROM st", token);
        foreach (var sql in new[] { "ANALYZE", "ANALYZE;", " analyze\tst ; ", AnalyzeTable })
        {
            await Assert.That(await database.ExecuteSqlAsync(sql, token)).IsEqualTo(0L);
        }

        await Assert.That(Value(await Plan(database.Current, SelectAll), StatisticsVersion)).IsNotEqualTo("none");
        await Assert.That(async () => await database.ExecuteSqlAsync("ANALYZE missing", token)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("ANALYZE st_view", token)).Throws<InvalidOperationException>();
        foreach (var sql in new[] { "ANALYZE st v", "ANALYZE st-x", "ANALYZEX" })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
        }
    }

    /// <summary>Resolves ANALYZE targets through the same schema and search path as queries.</summary>
    /// <param name="persistent">Whether to exercise the file-backed dispatcher.</param>
    /// <param name="target">Qualified or search-path target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "reporting.st")]
    [Arguments(false, "reactivedb.reporting.st")]
    [Arguments(false, "st")]
    [Arguments(true, "reporting.st")]
    [Arguments(true, "reactivedb.reporting.st")]
    [Arguments(true, "st")]
    public async Task AnalyzeResolvesSchemaTargets(bool persistent, string target)
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var file = await DatabaseFile.OpenAsync(Path.Combine(directory.FullName, "schemas.dbrx"), new(), token);
            var memory = new Database();
            ISqlExecutor executor = persistent ? file : memory;
            foreach (var statement in new[] { CreateStats, "CREATE SCHEMA reporting", "CREATE TABLE reporting.st(id INT PRIMARY KEY)", "INSERT INTO reporting.st VALUES (1)", "USE reporting" })
            {
                _ = await executor.ExecuteSqlAsync(statement, token);
            }

            var snapshot = persistent ? file.Current : memory.Current;
            await Assert.That(await executor.ExecuteSqlAsync($"ANALYZE {target}", token)).IsEqualTo(0L);
            var layout = ((SqlTable)snapshot.Tables[SqlSchemaNames.Key("reporting", "st")]).Layout;
            await Assert.That(SqlStatistics.Find(layout)!.Rows).IsEqualTo(1L);
            await Assert.That(SqlStatistics.Find(((SqlTable)snapshot.Tables["st"]).Layout)).IsNull();
            await Assert.That(Value(await Plan(snapshot, "SELECT id FROM reporting.st"), StatisticsVersion)).IsNotEqualTo("none");
            await Assert.That(async () => await executor.ExecuteSqlAsync("ANALYZE reporting.missing", token)).Throws<KeyNotFoundException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Never replaces newer statistics with statistics collected from an older table version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OlderSnapshotsDoNotReplaceNewerStatistics()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateStats, token);
        var old = database.Current;
        _ = await database.ExecuteSqlAsync("INSERT INTO st VALUES (1, 1, 1, 1)", token);
        _ = await database.ExecuteSqlAsync(AnalyzeTable, token);
        var layout = ((SqlTable)database.Current.Tables["st"]).Layout;
        var current = SqlStatistics.Find(layout)!;
        SqlStatistics.Analyze(old, "st", token);
        await Assert.That(SqlStatistics.Find(layout)).IsSameReferenceAs(current);
        SqlStatistics.Analyze(database.Current, "st", token);
        await Assert.That(SqlStatistics.Find(layout)!.Version).IsGreaterThan(current.Version);
        await Assert.That(SqlStatistics.Find(layout)!.Rows).IsEqualTo(1L);
    }

    /// <summary>File-backed databases analyze in memory and lose statistics on reopen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReopenResetsStatistics()
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "statistics.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync(CreateStats, token);
                _ = await database.ExecuteSqlAsync("INSERT INTO st VALUES (1, 1, 1, 1)", token);
                var version = database.Current.Version;
                await Assert.That(await database.ExecuteSqlAsync(AnalyzeTable, token)).IsEqualTo(0L);
                await Assert.That(database.Current.Version).IsEqualTo(version);
                await Assert.That(Value(await Plan(database.Current, SelectAll), StatisticsVersion)).IsNotEqualTo("none");
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That(Value(await Plan(reopened.Current, SelectAll), StatisticsVersion)).IsEqualTo("none");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Applies column and index statistics to scan and residual estimates.</summary>
    /// <param name="predicate">WHERE clause.</param>
    /// <param name="scan">Expected scan estimate.</param>
    /// <param name="filtered">Expected residual estimate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("k = 1", "25", "25")]
    [Arguments("k = 1 AND v = 3", "25", "2")]
    [Arguments("k = 1 AND v IN (1, 2, NULL)", "25", "5")]
    [Arguments("k = 1 AND w IS NULL", "25", "25")]
    [Arguments("k = 1 AND w IS NOT NULL", "25", "0")]
    [Arguments("k = 1 AND v > 3", "25", "8")]
    [Arguments("k = 1 AND w = 4", "25", "0")]
    [Arguments("k IN (1, 2)", "50", "50")]
    [Arguments("id IN (1, 2, 1000)", "3", "3")]
    [Arguments("id = 7", "1", "1")]
    [Arguments("v = 3", "100", "10")]
    [Arguments("k = 1 OR v = 3", "100", Unknown)]
    public async Task StatisticsEstimates(string predicate, string scan, string filtered)
    {
        var database = await AnalyzedAsync();
        var plan = await Plan(database.Current, $"SELECT id FROM st WHERE {predicate}");
        await Assert.That(Value(plan, ScanEstimate)).IsEqualTo(scan);
        await Assert.That(Value(plan, EstimateSource)).IsEqualTo("statistics");
        await Assert.That(Value(plan, FilterEstimate)).IsEqualTo(filtered);
        await Assert.That(Value(plan, "statistics_fresh")).IsEqualTo("True");
    }

    /// <summary>Falls back to exact candidates for indexes created after collection and handles empty statistics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StatisticsFallbacksAndEmptyTables()
    {
        var token = CancellationToken.None;
        var database = await AnalyzedAsync();
        _ = await database.ExecuteSqlAsync("CREATE INDEX st_v ON st(v)", token);
        var late = await Plan(database.Current, "SELECT id FROM st WHERE v = 3");
        await Assert.That(Value(late, ScanIndex)).IsEqualTo("st_v (v)");
        await Assert.That(Value(late, EstimateSource)).IsEqualTo("exact");
        await Assert.That(Value(late, ScanEstimate)).IsEqualTo("10");
        var unfiltered = await Plan(database.Current, SelectAll);
        await Assert.That(Has(unfiltered, FilterEstimate)).IsFalse();
        await Assert.That(Value(unfiltered, ScanEstimate)).IsEqualTo("100");

        var empty = new Database();
        _ = await empty.ExecuteSqlAsync(CreateStats, token);
        _ = await empty.ExecuteSqlAsync(CreateKeyIndex, token);
        _ = await empty.ExecuteSqlAsync(AnalyzeTable, token);
        var plan = await Plan(empty.Current, "SELECT id FROM st WHERE k = 1 AND v = 2 AND w IS NULL");
        await Assert.That(Value(plan, ScanEstimate)).IsEqualTo("0");
        await Assert.That(Value(plan, FilterEstimate)).IsEqualTo("0");

        var plain = new Database();
        _ = await plain.ExecuteSqlAsync("CREATE TABLE plain(k INT, v INT)", token);
        _ = await plain.ExecuteSqlAsync("INSERT INTO plain SELECT i % 4, i FROM range(8) t(i)", token);
        _ = await plain.ExecuteSqlAsync("ANALYZE plain", token);
        var sequential = await Plan(plain.Current, "SELECT v FROM plain WHERE k = 1");
        await Assert.That(Value(sequential, "scan")).IsEqualTo("sequential");
        await Assert.That(Value(sequential, FilterEstimate)).IsEqualTo("2");
        var sampled = await Plan(plain.Current, "SELECT v FROM plain WHERE k = 1 USING SAMPLE 2 ROWS (reservoir, 1)");
        await Assert.That(Value(sampled, FilterEstimate)).IsEqualTo(Unknown);
    }

    /// <summary>Recognizes only failure-free conjuncts and splits on top-level AND.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PredicateRecognition()
    {
        await Assert.That(string.Join("|", SqlPredicateTerms.Split("s = 'it''s AND x' AND k = 1")!)).IsEqualTo("s = 'it''s AND x' | k = 1");
        await Assert.That(string.Join("|", SqlPredicateTerms.Split("s = 'open AND k = 1")!)).IsEqualTo("s = 'open AND k = 1");
        await Assert.That(string.Join("|", SqlPredicateTerms.Split("\"k\" = 1 AND (a AND b) AND s = ''")!)).IsEqualTo("\"k\" = 1 | (a AND b) | s = ''");
        foreach (var text in new[] { "k = 1 OR k = 2", "k BETWEEN 1 AND 2", "CASE WHEN k = 1 THEN TRUE END AND k = 1", "_or = 1" })
        {
            await Assert.That(SqlPredicateTerms.Split(text)).IsNull();
        }

        var layout = new SqlLayout("id INT PRIMARY KEY, k INT, s TEXT");
        foreach (var text in new[] { "missing = 1", "k = 'abc'", "k > 'abc'", "missing IS NULL", "missing IN (1)", "k IN ('a', 1)", "k + 1 = 2", "\"k\" = 1", "k = 1 OR k = 2" })
        {
            await Assert.That(SqlPredicateTerms.Bind(layout, "t", text)).IsNull();
        }

        var terms = SqlPredicateTerms.Bind(layout, "t", "k IN (1, NULL, 1) AND k IS NOT NULL AND s IS NULL AND k >= 1 AND t.k = 2")!;
        await Assert.That(string.Join(",", Array.ConvertAll(terms, static term => term.Kind))).IsEqualTo("List,IsNotNull,IsNull,Comparison,Equality");
        await Assert.That(terms[0].Keys!.Count).IsEqualTo(1);
    }

    /// <summary>Considers every usable key shape and keeps the earliest path on equal candidate counts.</summary>
    /// <param name="declaration">Table declaration.</param>
    /// <param name="index">Additional index statement, if any.</param>
    /// <param name="predicate">WHERE clause.</param>
    /// <param name="expected">Expected scan label.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a INT, b INT, c INT", "CREATE INDEX px_a ON px(a)", "a = 1 AND a = 2", "lookup index")]
    [Arguments("a INT, b INT, c INT", "CREATE INDEX px_ab ON px(a, b)", "a IN (1, 2) AND b = 1", "sequential")]
    [Arguments("a INT, b INT, c INT, PRIMARY KEY (a, b)", "CREATE INDEX px_c ON px(c)", "a IN (1, 2) AND c = 1", "lookup index")]
    [Arguments("a INT PRIMARY KEY, b INT, c INT", "CREATE UNIQUE INDEX px_bc ON px(b, c)", "b IN (1, 2) AND a = 1", "primary index")]
    [Arguments("a INT PRIMARY KEY, b INT, c INT", "CREATE UNIQUE INDEX px_b ON px(b)", "b IN (1, 2, 99) AND c IN (1)", "unique index IN")]
    [Arguments("a INT PRIMARY KEY, b INT, c INT", "CREATE UNIQUE INDEX px_b ON px(b)", "b = 2 AND a = 2", "primary index")]
    [Arguments("a INT PRIMARY KEY, b INT, c INT", "CREATE UNIQUE INDEX px_b ON px(b)", "b = 99 AND c = 1", "unique index")]
    [Arguments("a INT PRIMARY KEY, b INT UNIQUE, c INT", "CREATE INDEX px_c ON px(c)", "c IN (1) AND b IN (3, 4)", "lookup index IN")]
    public async Task AccessPathShapes(string declaration, string index, string predicate, string expected)
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE px({declaration})", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO px VALUES (1, 1, 1), (2, 2, 1), (3, 3, 2), (4, 4, 2)", token);
        var reference = database.Current;
        _ = await database.ExecuteSqlAsync(index, token);
        var sql = $"SELECT a, b, c FROM px WHERE {predicate} ORDER BY a, b";
        await Assert.That(Value(await Plan(database.Current, sql), "scan")).IsEqualTo(expected);
        var actual = await database.Current.QuerySql(sql, token).Select(static row => $"{row["a"]},{row["b"]},{row["c"]}").ToArrayAsync(token);
        var wanted = await reference.QuerySql(sql, token).Select(static row => $"{row["a"]},{row["b"]},{row["c"]}").ToArrayAsync(token);
        await Assert.That(actual).IsEquivalentTo(wanted, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Retains one entry per column and index regardless of row count and stay published, but stale, after the rows change.</summary>
    /// <param name="rows">Analyzed row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(100)]
    [Arguments(10_000)]
    public async Task RetainedStatisticsAreBoundedBySchema(int rows)
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateStats, token);
        _ = await database.ExecuteSqlAsync($"INSERT INTO st SELECT i, i % 4, i * 2, NULL FROM range({rows}) t(i)", token);
        _ = await database.ExecuteSqlAsync(CreateKeyIndex, token);
        _ = await database.ExecuteSqlAsync(AnalyzeTable, token);
        var statistics = SqlStatistics.Find(((SqlTable)database.Current.Tables["st"]).Layout)!;
        await Assert.That(statistics.Rows).IsEqualTo((long)rows);
        await Assert.That(statistics.Columns.Length).IsEqualTo(FixtureColumns);
        await Assert.That(statistics.Indexes.Count).IsEqualTo(FixtureIndexes);

        _ = await database.ExecuteSqlAsync("DELETE FROM st", token);
        await Assert.That(SqlStatistics.Find(((SqlTable)database.Current.Tables["st"]).Layout)).IsSameReferenceAs(statistics);
        await Assert.That(Value(await Plan(database.Current, SelectAll), "statistics_fresh")).IsEqualTo("False");
    }

    /// <summary>Creates an analyzed table with a lookup on <c>k</c> (four groups of 25), ten <c>v</c> values and an all-NULL <c>w</c>.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> AnalyzedAsync()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateStats, token);
        _ = await database.ExecuteSqlAsync("INSERT INTO st SELECT i, i % 4, i % 10, NULL FROM range(100) t(i)", token);
        _ = await database.ExecuteSqlAsync(CreateKeyIndex, token);
        _ = await database.ExecuteSqlAsync(AnalyzeTable, token);
        return database;
    }

    /// <summary>Explains a query.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Plan rows.</returns>
    private static async Task<Row[]> Plan(DatabaseSnapshot snapshot, string sql) =>
        await snapshot.QuerySql($"EXPLAIN {sql}", CancellationToken.None).ToArrayAsync();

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
