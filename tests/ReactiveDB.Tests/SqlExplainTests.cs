// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bound plans without executing their source.</summary>
public sealed class SqlExplainTests
{
    /// <summary>Plan field name column.</summary>
    private const string ExplainKey = "explain_key";

    /// <summary>Plan field value column.</summary>
    private const string ExplainValue = "explain_value";

    /// <summary>Unindexed scan label.</summary>
    private const string Sequential = "sequential";

    /// <summary>Primary equality scan label.</summary>
    private const string Primary = "primary index";

    /// <summary>Unique equality scan label.</summary>
    private const string Unique = "unique index";

    /// <summary>Nonunique list scan label.</summary>
    private const string LookupList = "lookup index IN";

    /// <summary>Pre-filter candidate count field.</summary>
    private const string CandidateRows = "scan_candidate_rows";

    /// <summary>Lookup index fixture statement.</summary>
    private const string CreateLookup = "CREATE INDEX evidence_qty ON evidence(qty)";

    /// <summary>Reports real index decisions and leaves data unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundPlans()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE evidence (id INT PRIMARY KEY, code TEXT UNIQUE, qty INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO evidence VALUES (1, 'a', 2)", token);
        foreach (var (sql, scan) in new[]
        {
            ("SELECT id FROM evidence", Sequential),
            ("SELECT id FROM evidence WHERE id = 1 ORDER BY id LIMIT 1 OFFSET 0", Primary),
            ("SELECT code FROM evidence WHERE code = 'a'", Unique),
            ("SELECT id FROM evidence WHERE qty > 0", Sequential),
        })
        {
            var rows = await db.Current.QuerySql($"EXPLAIN {sql}", token).ToArrayAsync(token);
            await Assert.That(Array.Exists(rows, row => Equals(row[ExplainKey], "scan") && Equals(row[ExplainValue], scan))).IsTrue();
            await Assert.That(Array.Exists(rows, static row => Equals(row[ExplainKey], "projection"))).IsTrue();
        }

        _ = await db.ExecuteSqlAsync(CreateLookup, token);
        var indexed = await db.Current.QuerySql("EXPLAIN SELECT id FROM evidence WHERE qty = 2", token).ToArrayAsync(token);
        await Assert.That(Array.Exists(indexed, static row => Equals(row[ExplainValue], "lookup index"))).IsTrue();
        var source = await db.Current.QuerySql("SELECT * FROM evidence", token).ToArrayAsync(token);
        await Assert.That(source.Length).IsEqualTo(1);
        const int quantity = 2;
        await Assert.That(source[0]["qty"]).IsEqualTo(quantity);
        var analyzed = await db.Current.QuerySql("EXPLAIN ANALYZE SELECT * FROM evidence", token).ToArrayAsync(token);
        await Assert.That(analyzed.Length > 0).IsTrue();
        await Assert.That(async () => await db.Current.QuerySql("EXPLAIN", token).ToArrayAsync(token)).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("EXPLAINSELECT * FROM evidence", token).ToArrayAsync(token)).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("EXPLAIN SELECT missing FROM evidence", token).ToArrayAsync(token)).Throws<ArgumentException>();
        var plan = await db.Current.QuerySql("EXPLAIN SELECT 1 / 0 AS never_evaluated FROM evidence", token).ToArrayAsync(token);
        await Assert.That(plan.Length > 0).IsTrue();
    }

    /// <summary>Counts the full candidate set independently of output limits and residual predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScanCandidateCounts()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE evidence (id INT PRIMARY KEY, code TEXT UNIQUE, qty INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO evidence VALUES (1, 'a', 2), (2, 'b', 2), (3, 'c', 3), (4, NULL, NULL)", token);
        _ = await db.ExecuteSqlAsync(CreateLookup, token);
        foreach (var (predicate, scan, candidates) in new[]
        {
            ("id = 1", Primary, "1"),
            ("id = 99", Primary, "0"),
            ("id = 9999999999999999999999999", Sequential, "4"),
            ("id IN (1, 1, 99, NULL)", "primary index IN", "1"),
            ("code = 'a'", Unique, "1"),
            ("code = 'missing'", Unique, "0"),
            ("code IN ('a', 'a', 'missing', NULL)", "unique index IN", "1"),
            ("code COLLATE nocase = 'A'", Sequential, "4"),
            ("qty = 2", "lookup index", "2"),
            ("qty IN (2, 2.0, NULL)", LookupList, "2"),
            ("qty IN (2, 3, 99, NULL)", LookupList, "3"),
            ("qty IN (NULL)", LookupList, "0"),
        })
        {
            var plan = await db.Current.QuerySql($"EXPLAIN SELECT id FROM evidence WHERE {predicate} LIMIT 1", token).ToArrayAsync(token);
            await Assert.That(PlanValue(plan, "scan")).IsEqualTo(scan);
            await Assert.That(PlanValue(plan, CandidateRows)).IsEqualTo(candidates);
        }
    }

    /// <summary>Measures candidate reduction and verifies the same ordered page under two distributions.</summary>
    /// <param name="expression">Input distribution for the indexed column.</param>
    /// <param name="count">Expected candidates from the selected groups.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("i % 16", "32")]
    [Arguments("CASE WHEN i < 250 THEN 1 ELSE i END", "250")]
    public async Task IndexedCandidatesMatchReference(string expression, string count)
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string query = "SELECT id FROM evidence WHERE qty IN (1, 2, 2, NULL) ORDER BY id DESC LIMIT 10 OFFSET 1";
        const string explain = $"EXPLAIN ANALYZE {query}";
        _ = await db.ExecuteSqlAsync("CREATE TABLE evidence (id INT PRIMARY KEY, qty INT)", token);
        _ = await db.ExecuteSqlAsync($"INSERT INTO evidence SELECT i, {expression} FROM range(256) t(i)", token);
        var snapshot = db.Current;
        var reference = await snapshot.QuerySql(query, token).Select(static row => row["id"]).ToArrayAsync(token);
        _ = await db.ExecuteSqlAsync(CreateLookup, token);
        var actual = await db.Current.QuerySql(query, token).Select(static row => row["id"]).ToArrayAsync(token);
        await Assert.That(actual).IsEquivalentTo(reference, TUnit.Assertions.Enums.CollectionOrdering.Matching);

        var before = await snapshot.QuerySql(explain, token).ToArrayAsync(token);
        var after = await db.Current.QuerySql(explain, token).ToArrayAsync(token);
        await Assert.That(PlanValue(before, CandidateRows)).IsEqualTo("256");
        await Assert.That(PlanValue(after, CandidateRows)).IsEqualTo(count);
        await Assert.That(PlanValue(after, "actual_rows")).IsEqualTo("10");
    }

    /// <summary>Rejects invalid direct bindings before resolving any source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidBindings()
    {
        await Assert.That(static () => SqlExplain.Bind(null!, static _ => throw new InvalidOperationException(), 0, null, default, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlExplain.Bind("EXPLAIN SELECT 1", null!, 0, null, default, default)).Throws<ArgumentNullException>();
        await Assert.That(static () =>
            SqlExplain.Bind("EXPLAIN SELECT 1", static _ => throw new InvalidOperationException(), 0, null, default, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Finds a named field in an EXPLAIN response.</summary>
    /// <param name="plan">Returned plan rows.</param>
    /// <param name="key">Field to look up.</param>
    /// <returns>The field value.</returns>
    /// <exception cref="InvalidOperationException">The plan does not contain the field.</exception>
    private static object? PlanValue(IReadOnlyDictionary<string, object?>[] plan, string key)
    {
        foreach (var row in plan)
        {
            if (Equals(row[ExplainKey], key))
            {
                return row[ExplainValue];
            }
        }

        throw new InvalidOperationException($"Missing EXPLAIN field: {key}");
    }
}
