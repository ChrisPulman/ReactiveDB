// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies uniform, row-level and block-level selection through the SQL pipeline.</summary>
public sealed class SamplingTests
{
    /// <summary>Exercises bounded draws when a large bound requires rejection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Bounded()
    {
        const long limit = 6_000_000_000_000_000_000L;
        const int draws = 128;
        var generator = new SqlSampleRandom(0);
        for (var i = 0; i < draws; i++)
        {
            var value = generator.Below(limit);
            await Assert.That(value is >= 0 and < limit).IsTrue();
        }
    }

    /// <summary>Checks repeatable enumeration, cardinality, distinct entries and both seed forms.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Repeatable()
    {
        const int requested = 13;
        var snapshot = new Database().Current;
        const string sql = "SELECT i FROM range(200) r(i) USING SAMPLE 13 ROWS (reservoir, 42) ORDER BY i";
        var rows = snapshot.QuerySql(sql, CancellationToken.None).Select(static row => (long)row["i"]!);
        var first = await rows.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(requested);
        await Assert.That(new HashSet<long>(first).Count).IsEqualTo(requested);
        var again = await rows.ToArrayAsync();
        await Assert.That(first.SequenceEqual(again)).IsTrue();
        var alternative = snapshot.QuerySql(
            "SELECT i FROM range(200) r(i) TABLESAMPLE reservoir(13 ROWS) REPEATABLE(42) ORDER BY i",
            CancellationToken.None).Select(static row => (long)row["i"]!);
        var other = await alternative.ToArrayAsync();
        await Assert.That(first.SequenceEqual(other)).IsTrue();
        await Assert.That(first.Contains(0L) && first[^1] < requested).IsFalse();
    }

    /// <summary>Exercises percentages, empty populations and samples larger than the source.</summary>
    /// <param name="syntax">Sample clause.</param>
    /// <param name="expected">Number of selected rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("USING SAMPLE 0 ROWS", 0)]
    [Arguments("USING SAMPLE 2147483647", 10)]
    [Arguments("TABLESAMPLE (100 PERCENT)", 10)]
    [Arguments("USING SAMPLE 0%", 0)]
    [Arguments("USING SAMPLE 25% (reservoir, 1)", 3)]
    [Arguments("USING SAMPLE reservoir(12.5 PERCENT) REPEATABLE (7)", 1)]
    [Arguments("TABLESAMPLE 8 ROWS USING SAMPLE 3 ROWS", 3)]
    public async Task Cardinality(string syntax, int expected)
    {
        var rows = new Database().Current.QuerySql($"SELECT i FROM range(10) r(i) {syntax}", CancellationToken.None);
        await Assert.That(await rows.CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Checks individual row decisions, whole blocks and repeatability in order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Streaming()
    {
        const int block = 2048;
        const int population = 8192;
        var snapshot = new Database().Current;
        var sample = snapshot.QuerySql(
            "SELECT i FROM range(8192) r(i) USING SAMPLE bernoulli(50%) REPEATABLE(42)",
            CancellationToken.None).Select(static row => (long)row["i"]!);
        var rows = await sample.ToArrayAsync();
        await Assert.That(rows.Length is > 0 and < population).IsTrue();
        var again = await sample.ToArrayAsync();
        await Assert.That(rows.SequenceEqual(again)).IsTrue();
        var blocks = await snapshot.QuerySql("SELECT i FROM range(8192) r(i) USING SAMPLE 50% (system, 42)", CancellationToken.None).CountAsync();
        await Assert.That(blocks is > 0 and < population).IsTrue();
        await Assert.That(blocks % block).IsEqualTo(0);
    }

    /// <summary>Verifies input sampling before joining and query sampling before aggregation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Joins()
    {
        const long pairs = 6;
        const long subset = 4;
        await GroupingAssertions.CheckAsync(
            "SELECT count(*) AS n FROM range(10) a(i) TABLESAMPLE 2 ROWS CROSS JOIN range(10) b(j) TABLESAMPLE 3 ROWS",
            [[pairs]]);
        await GroupingAssertions.CheckAsync(
            "SELECT count(*) AS n FROM range(10) a(i) CROSS JOIN range(10) b(j) USING SAMPLE 4 ROWS",
            [[subset]]);
        await GroupingAssertions.CheckAsync(
            "SELECT count(*) AS n FROM range(20) a(i) TABLESAMPLE 3 ROWS CROSS JOIN range(10) b(j) TABLESAMPLE 2 ROWS USING SAMPLE 4 ROWS (reservoir, 42)",
            [[subset]]);
        await GroupingAssertions.CheckAsync("SELECT count(*) AS n FROM range(0) r(i) USING SAMPLE 3 ROWS", [[0L]]);
    }

    /// <summary>Checks sampling before WHERE even for indexed predicates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Index()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO items VALUES (1),(2),(3),(4)", CancellationToken.None);
        var chosen = await database.Current.QuerySql("SELECT id FROM items USING SAMPLE 1 ROWS (reservoir, 42)", CancellationToken.None).SingleAsync();
        const int second = 2;
        var other = chosen["id"] is 1 ? second : 1;
        var filtered = database.Current.QuerySql($"SELECT id FROM items WHERE id = {other} USING SAMPLE 1 ROWS (reservoir, 42)", CancellationToken.None);
        await Assert.That(await filtered.AnyAsync()).IsFalse();
        var relation = database.Current.QuerySql($"SELECT id FROM items TABLESAMPLE reservoir(1) REPEATABLE(42) WHERE id = {other}", CancellationToken.None);
        await Assert.That(await relation.AnyAsync()).IsFalse();
    }

    /// <summary>Disposes a partial scan and cancels while consuming a sample.</summary>
    /// <param name="syntax">Sampling strategy.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("10 ROWS (reservoir, 42)")]
    [Arguments("50% (reservoir, 42)")]
    [Arguments("50% (bernoulli, 42)")]
    public async Task Partial(string syntax)
    {
        var snapshot = new Database().Current;
        var sql = $"SELECT i FROM range(100) r(i) USING SAMPLE {syntax}";
        var first = await snapshot.QuerySql($"{sql} LIMIT 1", CancellationToken.None).CountAsync();
        await Assert.That(first).IsEqualTo(1);
        using var stop = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var query = snapshot.QuerySql(sql, stop.Token);
        await Assert.That(await query.CountAsync(reader.Token)).IsGreaterThan(0);
        await using var cursor = query.GetAsyncEnumerator(reader.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await reader.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects invalid probabilities, seeds, methods and counts at bind time.</summary>
    /// <param name="syntax">Invalid sample.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("101%")]
    [Arguments("50% (unknown)")]
    [Arguments("2 ROWS (system)")]
    [Arguments("0.5 ROWS")]
    [Arguments("5% (bernoulli, 9999999999999999999999)")]
    [Arguments("nonsense")]
    public async Task Invalid(string syntax) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT i FROM range(10) r(i) USING SAMPLE {syntax}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
