// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>OPTIMIZER-10: structured plans follow the versioned schema and measure exactly one execution.</summary>
public sealed class SqlExplainJsonTests
{
    /// <summary>Tables, indexes and a view for representative plans.</summary>
    private const string Schema =
        "CREATE TABLE t (id INTEGER PRIMARY KEY, k INTEGER, v INTEGER); INSERT INTO t SELECT i, i % 5, i * 2 FROM range(100) r(i); "
        + "CREATE INDEX t_k ON t (k); CREATE TABLE u (uid INTEGER, w VARCHAR); INSERT INTO u VALUES (1, 'a'), (2, 'b'); "
        + "CREATE VIEW three AS SELECT k, v FROM t WHERE k = 3";

    /// <summary>Indexed top-N query.</summary>
    private const string Indexed = "SELECT id FROM t WHERE k = 3 AND v > 10 ORDER BY id LIMIT 3";

    /// <summary>Measured totals of a document.</summary>
    private const string Execution = "execution";

    /// <summary>Measured rows of an operator.</summary>
    private const string ActualRows = "actual_rows";

    /// <summary>Rows with one key.</summary>
    private const int IndexedRows = 20;

    /// <summary>Every representative plan validates, and both modes report the same operators.</summary>
    /// <param name="sql">Query to explain.</param>
    /// <param name="expected">Operator tree.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1", "projection(input:source)")]
    [Arguments("SELECT 1 / 0 FROM t WHERE FALSE", "projection(input:scan)")]
    [Arguments(Indexed, "projection(input:scan)")]
    [Arguments("SELECT k, v FROM three", "projection(input:projection(input:scan))")]
    [Arguments("SELECT k, SUM(v) FROM t GROUP BY k HAVING SUM(v) > 5", "aggregate(input:scan)")]
    [Arguments("SELECT id, ROW_NUMBER() OVER (ORDER BY id) AS n FROM t", "window(input:scan)")]
    [Arguments("SELECT DISTINCT k FROM t", "projection(input:scan)")]
    [Arguments("SELECT x FROM (VALUES (1), (2)) v(x)", "projection(input:projection(input:source))")]
    [Arguments("SELECT id FROM t JOIN u ON id = uid", "projection(input:join(input:projection(input:scan), input:projection(input:scan)))")]
    [Arguments(
        "SELECT a.uid FROM u a JOIN (SELECT id FROM t WHERE id < 9) b ON a.uid = b.id",
        "projection(input:join(input:projection(input:scan), input:projection(input:projection(input:scan))))")]
    [Arguments(
        "SELECT a.uid FROM u a JOIN u b ON a.uid = b.uid WHERE EXISTS (SELECT 1 FROM t WHERE id = a.uid)",
        "projection(subquery:projection(input:projection(input:scan)), input:join(input:projection(input:scan), input:source))")]
    [Arguments(
        "SELECT a.id FROM (SELECT id FROM t WHERE id < 9) a JOIN t b ON a.id = b.id JOIN (SELECT uid FROM u) c ON c.uid = b.id",
        "projection(input:join(input:join(input:projection(input:projection(input:scan)), input:projection(input:scan)), input:projection(input:projection(input:projection(input:scan)))))")]
    [Arguments("SELECT i, uid FROM range(3) r(i) JOIN u ON i = uid", "projection(input:join(input:projection(input:source), input:projection(input:scan)))")]
    [Arguments(
        "SELECT uid FROM u UNION SELECT id FROM t WHERE id = 1 ORDER BY uid LIMIT 1",
        "projection(input:set(input:projection(input:scan), input:projection(input:scan)))")]
    [Arguments(
        "SELECT x FROM (SELECT uid AS x FROM u) a EXCEPT SELECT y FROM (SELECT id AS y FROM t) b",
        "set(input:projection(input:projection(input:scan)), input:projection(input:projection(input:scan)))")]
    [Arguments("SELECT id FROM t WHERE v > (SELECT AVG(v) FROM t)", "projection(subquery:aggregate(input:projection(input:scan)), input:source)")]
    [Arguments("WITH c AS (SELECT k FROM t) SELECT k FROM c UNION ALL SELECT uid FROM u", null)]
    [Arguments("WITH RECURSIVE r(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM r WHERE n < 5) SELECT n FROM r", null)]
    [Arguments("WITH RECURSIVE r(n) AS (SELECT uid FROM u UNION SELECT n + 1 FROM r WHERE n < 5) SELECT n FROM r", null)]
    [Arguments(
        "WITH RECURSIVE a(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM b WHERE n < 5), b(n) AS (SELECT 2 UNION ALL SELECT n + 1 FROM a WHERE n < 5) SELECT n FROM a",
        null)]
    [Arguments("SELECT a.uid, l.id FROM u a, LATERAL (SELECT id FROM t WHERE id = a.uid) l", null)]
    public async Task RepresentativePlansFollowTheSchema(string sql, string? expected)
    {
        var database = await CreateAsync();
        var plan = await SqlExplainJsonFixture.ReadAsync(database, sql, false);
        var measured = await SqlExplainJsonFixture.ReadAsync(database, sql, true);
        var tree = SqlExplainJsonFixture.Tree(plan);
        await Assert.That((sql, SqlExplainJsonFixture.Tree(measured))).IsEqualTo((sql, tree));
        await Assert.That((sql, tree)).IsEqualTo((sql, expected ?? tree));
        await Assert.That(plan.GetProperty(Execution).ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(plan.GetProperty(SqlExplainJsonFixture.Nodes)[0].GetProperty(ActualRows).ValueKind).IsEqualTo(JsonValueKind.Null);

        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(measured.GetProperty(Execution).GetProperty("output_rows").GetInt32()).IsEqualTo(rows.Length);
        await Assert.That(measured.GetProperty(SqlExplainJsonFixture.Nodes)[0].GetProperty(ActualRows).GetInt32()).IsEqualTo(rows.Length);
    }

    /// <summary>Definitions and recursive members keep their role in the tree.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinitionsAndStepsKeepTheirRole()
    {
        var database = await CreateAsync();
        var union = SqlExplainJsonFixture.Tree(await SqlExplainJsonFixture.ReadAsync(database, "WITH c AS (SELECT k FROM t) SELECT k FROM c UNION ALL SELECT uid FROM u", false));
        await Assert.That(union).StartsWith("set(");
        await Assert.That(union).Contains("definition:projection(input:");
        const string recursive = "WITH RECURSIVE r(n) AS (SELECT uid FROM u UNION ALL SELECT n + 1 FROM r WHERE n < 5) SELECT n FROM r";
        var recursion = SqlExplainJsonFixture.Tree(await SqlExplainJsonFixture.ReadAsync(database, recursive, false));
        await Assert.That(recursion).Contains("definition:recursion(input:projection(input:");
        await Assert.That(recursion).Contains("step:projection(");
    }

    /// <summary>Plan fields have JSON types, and unknown numbers are explicit null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PropertiesAreTyped()
    {
        var database = await CreateAsync();
        var plan = await SqlExplainJsonFixture.ReadAsync(database, Indexed, false);
        await Assert.That(SqlExplainJsonFixture.Property(plan, 0, "filter")).IsEqualTo("true");
        await Assert.That(SqlExplainJsonFixture.Property(plan, 0, "aggregate")).IsEqualTo("false");
        await Assert.That(SqlExplainJsonFixture.Property(plan, 0, "limit")).IsEqualTo("3");
        await Assert.That(SqlExplainJsonFixture.Property(plan, 0, "vectorized_batches")).IsEqualTo("null");
        await Assert.That(SqlExplainJsonFixture.Property(plan, 1, "scan")).IsEqualTo("\"lookup index\"");
        await Assert.That(SqlExplainJsonFixture.Property(plan, 1, "statistics_version")).IsEqualTo("null");
        await Assert.That(SqlExplainJsonFixture.Property(plan, 1, "scan_considered")).StartsWith("[\"lookup index");
        await Assert.That(plan.GetProperty(SqlExplainJsonFixture.Nodes)[1].GetProperty("estimated_rows").GetInt32()).IsEqualTo(IndexedRows);
        await Assert.That(plan.GetProperty("columns").GetRawText()).IsEqualTo("""[{"name":"id","type":"INTEGER"}]""");

        _ = await database.ExecuteSqlAsync("ANALYZE t", CancellationToken.None);
        var analyzed = await SqlExplainJsonFixture.ReadAsync(database, "SELECT id FROM t WHERE k = 3", true);
        await Assert.That(SqlExplainJsonFixture.Property(analyzed, 0, "limit")).IsEqualTo("null");
        await Assert.That(SqlExplainJsonFixture.Property(analyzed, 1, "statistics_fresh")).IsEqualTo("true");
        await Assert.That(SqlExplainJsonFixture.Property(analyzed, 1, "statistics_version")).IsNotEqualTo("null");
        await Assert.That(analyzed.GetProperty(SqlExplainJsonFixture.Nodes)[1].GetProperty(ActualRows).GetInt32()).IsEqualTo(IndexedRows);
    }

    /// <summary>A statement whose columns depend on data has an empty column list and a query root.</summary>
    /// <param name="sql">Query with a dynamic pivot.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH p AS (PIVOT u ON w USING COUNT(*)) SELECT * FROM p")]
    [Arguments("SELECT * FROM (PIVOT u ON w USING COUNT(*)) p")]
    [Arguments("SELECT * FROM (WITH p AS (PIVOT u ON w USING COUNT(*)) SELECT * FROM p) q")]
    public async Task DataDependentColumnsStayUnknown(string sql)
    {
        var database = await CreateAsync();
        var plan = await SqlExplainJsonFixture.ReadAsync(database, sql, false);
        await Assert.That(plan.GetProperty("columns").GetArrayLength()).IsEqualTo(0);
        await Assert.That(plan.GetProperty(SqlExplainJsonFixture.Nodes)[0].GetProperty("operator").GetString()).IsEqualTo("query");
        _ = await SqlExplainJsonFixture.ReadAsync(database, sql, true);
    }

    /// <summary>A finite budget reports its peak and its temporary storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BudgetReportsMemoryAndSpill()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync("CREATE TABLE s (id INTEGER, v VARCHAR); INSERT INTO s SELECT i, repeat('x', 40) FROM range(5000) r(i)", CancellationToken.None);
        const string sql = "SELECT id, v FROM s ORDER BY v, id DESC";
        var free = await SqlExplainJsonFixture.ReadAsync(database, sql, true);
        await Assert.That(free.GetProperty(Execution).GetProperty("peak_reserved_bytes").ValueKind).IsEqualTo(JsonValueKind.Null);
        _ = await database.ExecuteSqlAsync("SET query_memory_bytes = 262144", CancellationToken.None);
        var limited = await SqlExplainJsonFixture.ReadAsync(database, sql, true);
        await Assert.That(SqlExplainJsonFixture.Property(limited, 0, "sort")).IsEqualTo("\"spill-capable\"");
        await Assert.That(limited.GetProperty(Execution).GetProperty("peak_reserved_bytes").GetInt64()).IsGreaterThan(0);
        await Assert.That(limited.GetProperty(Execution).GetProperty("spill_bytes_written").GetInt64()).IsGreaterThan(0);
    }

    /// <summary>EXPLAIN reads no rows, and each enumeration of EXPLAIN ANALYZE reads the source once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnalyzeExecutesExactlyOnce()
    {
        var source = new CountingSource();
        var plan = SqlExplain.Bind("EXPLAIN (FORMAT JSON) SELECT * FROM evidence", _ => source, 0, null, default, default)!.Value;
        _ = await plan.Rows.ToArrayAsync();
        await Assert.That(source.Executions).IsEqualTo(0);
        var measured = SqlExplain.Bind("EXPLAIN (ANALYZE, FORMAT JSON) SELECT * FROM evidence", _ => source, 0, null, default, default)!.Value;
        await Assert.That(source.Executions).IsEqualTo(0);
        _ = await measured.Rows.ToArrayAsync();
        await Assert.That(source.Executions).IsEqualTo(1);
    }

    /// <summary>A reader may stop after the document without reading to the end of the stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnalyzeAllowsEarlyDisposal()
    {
        var database = await CreateAsync();
        await using var reader = database.Current.QuerySql("EXPLAIN (ANALYZE, FORMAT JSON) SELECT id FROM t", CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(SqlExplainJsonFixture.Violations((string)reader.Current[SqlExplainJsonFixture.Column]!)).IsEmpty();
    }

    /// <summary>The token of the binding and the token of the reader both apply to the measured execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AnalyzeCombinesBothTokens()
    {
        using var bound = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var source = new CountingSource();
        var measured = SqlExplain.Bind("EXPLAIN (ANALYZE, FORMAT JSON) SELECT * FROM evidence", _ => source, 0, null, default, bound.Token)!.Value;
        var documents = 0;
        await foreach (var row in measured.Rows.WithCancellation(reader.Token))
        {
            documents += SqlExplainJsonFixture.Violations((string)row[SqlExplainJsonFixture.Column]!).Count == 0 ? 1 : 0;
        }

        await Assert.That(documents).IsEqualTo(1);
        await Assert.That(source.Executions).IsEqualTo(1);
    }

    /// <summary>Options are accepted in any order and case, and text stays the default format.</summary>
    /// <param name="options">Option list.</param>
    /// <param name="column">First result column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("EXPLAIN (FORMAT JSON)", SqlExplainJsonFixture.Column)]
    [Arguments("explain(format  json,analyze)", SqlExplainJsonFixture.Column)]
    [Arguments("EXPLAIN (ANALYZE)", "explain_key")]
    [Arguments("EXPLAIN (FORMAT TEXT)", "explain_key")]
    [Arguments("EXPLAIN ( ANALYZE , FORMAT TEXT )\n", "explain_key")]
    public async Task OptionsSelectTheFormat(string options, string column)
    {
        var database = await CreateAsync();
        var rows = await database.Current.QuerySql($"{options}SELECT id FROM t", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0].ContainsKey(column)).IsTrue();
        var measured = Array.Exists(rows, static row => row.TryGetValue("explain_key", out var key) && Equals(key, ActualRows));
        await Assert.That(measured).IsEqualTo(column == "explain_key" && options.Contains("ANALYZE", StringComparison.Ordinal));
    }

    /// <summary>Unknown, repeated, empty and unfinished options are rejected.</summary>
    /// <param name="options">Invalid option list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("()")]
    [Arguments("(FORMAT JSON")]
    [Arguments("(FORMAT)")]
    [Arguments("(FORMAT XML)")]
    [Arguments("(FORMAT JSON, FORMAT TEXT)")]
    [Arguments("(ANALYZE, ANALYZE)")]
    [Arguments("(ANALYZE,)")]
    [Arguments("(VERBOSE)")]
    public async Task InvalidOptionsAreRejected(string options)
    {
        var database = await CreateAsync();
        await Assert.That(() => database.Current.QuerySql($"EXPLAIN {options} SELECT id FROM t", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => database.Current.QuerySql("EXPLAIN (FORMAT JSON) DELETE FROM t", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => database.Current.QuerySql("EXPLAIN (FORMAT JSON)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>The validator rejects documents that break any rule of the published schema.</summary>
    /// <param name="find">Text of a valid document.</param>
    /// <param name="replace">Invalid text.</param>
    /// <param name="violation">Expected violation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"version\":1", "\"version\":2", "$.version: const")]
    [Arguments("\"mode\":\"plan\"", "\"mode\":\"other\"", "$.mode: enum")]
    [Arguments("\"mode\":\"plan\",", "", "$.mode: required")]
    [Arguments("\"id\":0", "\"id\":-1", "$.nodes[0].id: minimum")]
    [Arguments("\"id\":0", "\"id\":0.5", "$.nodes[0].id: type")]
    [Arguments("\"id\":0", "\"id\":0,\"extra\":1", "$.nodes[0].extra: additionalProperties")]
    [Arguments("\"id\":0", "\"id\":0,\"id\":0", "$.nodes[0].id: repeated")]
    [Arguments("\"filter\":true", "\"filter\":\"True\"", "$.nodes[0].properties.filter: type")]
    [Arguments("\"filter\":true", "\"unlisted\":1", "$.nodes[0].properties.unlisted: type")]
    [Arguments("\"scan_considered\":[", "\"scan_considered\":[],\"scan_rejected\":[", "$.nodes[1].properties.scan_considered: minItems")]
    [Arguments("\"type\":\"INTEGER\"", "\"type\":true", "$.columns[0].type: type")]
    public async Task ValidatorRejectsInvalidDocuments(string find, string replace, string violation)
    {
        var text = await SqlExplainJsonFixture.TextAsync(await CreateAsync(), Indexed, false);
        await Assert.That(SqlExplainJsonFixture.Violations(text)).IsEmpty();
        var position = text.IndexOf(find, StringComparison.Ordinal);
        await Assert.That(position).IsGreaterThanOrEqualTo(0);
        await Assert.That(SqlExplainJsonFixture.Violations($"{text[..position]}{replace}{text[(position + find.Length)..]}")).Contains(violation);
    }

    /// <summary>The query guide documents the syntax and the current schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GuideDocumentsTheFormat()
    {
        var guide = SqlExplainJsonFixture.Resource("query-optimization.md");
        await Assert.That(guide).Contains("EXPLAIN (FORMAT JSON)");
        await Assert.That(guide).Contains("EXPLAIN (ANALYZE, FORMAT JSON)");
        await Assert.That(guide).Contains($"schemas/explain-v{SqlExplainJson.Version}.schema.json");
    }

    /// <summary>Creates the shared input.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteBatchAsync(Schema, CancellationToken.None);
        return database;
    }

    /// <summary>Counts scans of one external source.</summary>
    [System.Diagnostics.DebuggerDisplay("Executions = {Executions}")]
    private sealed class CountingSource : ISqlSource
    {
        /// <summary>Gets the number of started scans.</summary>
        internal int Executions { get; private set; }

        /// <inheritdoc/>
        public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) => new(["value"], Scan());

        /// <summary>Records each scan.</summary>
        /// <returns>One row.</returns>
        private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Scan()
        {
            await Task.CompletedTask;
            Executions++;
            yield return new Dictionary<string, object?> { ["value"] = 1 };
        }
    }
}
