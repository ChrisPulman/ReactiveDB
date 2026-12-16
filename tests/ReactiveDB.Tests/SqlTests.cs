// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the mapped SELECT grammar.</summary>
public sealed class SqlTests
{
    /// <summary>Projected column.</summary>
    private const string ValueColumn = "Value";

    /// <summary>Middle value.</summary>
    private const int Two = 2;

    /// <summary>Input size.</summary>
    private const int Three = 3;

    /// <summary>Reflection-free bindings.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        [ValueColumn] = static value => value,
        ["Text"] = static value => value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["Missing"] = static _ => null,
        ["Flag"] = static value => value == 1,
        ["First"] = static value => value == 1 ? value : null,
        ["Optional"] = static value => value == Two ? value : null,
    };

    /// <summary>Verifies stable paging and column projection.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FiltersOrdersProjectsAndPages()
    {
        var values = await Rows().QuerySql("SELECT Value FROM numbers WHERE Value >= 2 ORDER BY Value DESC LIMIT 1 OFFSET 1", Columns).ToArrayAsync();
        await Assert.That(values.Length).IsEqualTo(1);
        await Assert.That(values[0][ValueColumn]).IsEqualTo(Two);
        await Assert.That(values[0].Count).IsEqualTo(1);
    }

    /// <summary>Exercises comparison and ordering variants.</summary>
    /// <param name="suffix">Query clauses.</param>
    /// <param name="expected">Expected row count.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("", Three)]
    [Arguments("LIMIT 0", 0)]
    [Arguments("LIMIT 1 OFFSET 1", 1)]
    [Arguments("WHERE Value = 2", 1)]
    [Arguments("WHERE Value != 2", Two)]
    [Arguments("WHERE Value <> 1", Two)]
    [Arguments("WHERE Value > 1", Two)]
    [Arguments("WHERE Value < 2", 1)]
    [Arguments("WHERE Value <= 2", Two)]
    [Arguments("WHERE Optional IS NULL", Two)]
    [Arguments("WHERE Optional is not null", 1)]
    [Arguments("WHERE Missing = 2", 0)]
    [Arguments("WHERE Value = NULL", 0)]
    [Arguments("WHERE Text = '1'", 1)]
    [Arguments("ORDER BY Flag", Three)]
    [Arguments("ORDER BY Optional", Three)]
    [Arguments("ORDER BY Optional DESC", Three)]
    [Arguments("ORDER BY Missing", Three)]
    public async Task SelectVariants(string suffix, int expected)
    {
        var rows = Rows().QuerySql($"SELECT * FROM numbers {suffix}", Columns);
        await Assert.That(await rows.CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Checks nulls sort last and ties preserve input order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NullsSortLast()
    {
        var ordered = await Rows().QuerySql("SELECT Value FROM numbers ORDER BY First DESC", Columns).ToArrayAsync();
        await Assert.That(ordered[0][ValueColumn]).IsEqualTo(1);
        await Assert.That(ordered[1][ValueColumn]).IsEqualTo(Three);
        await Assert.That(ordered[Two][ValueColumn]).IsEqualTo(Two);
    }

    /// <summary>Checks group filtering before ordering and paging, without projecting hidden expressions.</summary>
    /// <param name="condition">Predicate on grouped rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("n > 1")]
    [Arguments("Flag = false")]
    [Arguments("count(*) >= 2 AND COUNT(*) <= 2")]
    [Arguments("SuM ( DISTINCT Value ) BETWEEN 4 AND 6")]
    [Arguments("AVG(Value) > 2 OR n IS NULL")]
    public async Task HavingFiltersGroups(string condition)
    {
        var query = $"SELECT COUNT(*) AS n FROM numbers WHERE Value IN (1, 2, 3) GROUP BY Flag HAVING {condition} ORDER BY n LIMIT 1";
        var result = await Rows().QuerySql(query, Columns).SingleAsync();
        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(result["n"]).IsEqualTo((long)Two);
    }

    /// <summary>Filters an empty global aggregate using its completed scalar values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GlobalHaving()
    {
        const string query = "SELECT COUNT(*) FROM numbers WHERE Value > 4 HAVING SUM(Value) IS NULL AND COUNT(*) = 0";
        var result = await Rows().QuerySql(query, Columns).SingleAsync();
        await Assert.That(result["COUNT(*)"]).IsEqualTo(0L);
        var rejected = Rows().QuerySql("SELECT SUM(Missing) AS s FROM numbers HAVING NOT s > 0", Columns);
        await Assert.That(await rejected.CountAsync()).IsEqualTo(0);
    }

    /// <summary>Rejects unsupported SQL and incompatible types.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidStatements()
    {
        await Assert.That(static () => Rows().QuerySql("DELETE FROM numbers", Columns)).Throws<FormatException>();
        await Assert.That(static () => Rows().QuerySql("SELECT Unknown FROM numbers", Columns)).Throws<ArgumentException>();
        await Assert.That(static () => Rows().QuerySql("SELECT Value,Value FROM numbers", Columns)).Throws<FormatException>();
        await Assert.That(static async () => await Rows().QuerySql("SELECT * FROM numbers WHERE Value = 'x'", Columns).CountAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Composes query and consumer cancellation tokens through multiple operators.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task QueryLifetime()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = Rows().QuerySql("SELECT Value FROM numbers", Columns, query.Token);
        var counts = rows.AggregateBy(static _ => 1, static _ => 0, static (count, _) => count + 1, null, query.Token);
        var scan = counts.ScanBy(static pair => pair.Key, static _ => 0, static (sum, pair) => sum + pair.Value, static (_, sum) => sum, null, query.Token);
        await using var reader = scan.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(reader.Current).IsEqualTo(Three);
        await Assert.That(await reader.MoveNextAsync()).IsFalse();
    }

    /// <summary>Checks grouped reductions, null keys, aliases, ordering and pagination.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupedResults()
    {
        const string sql = "SELECT Flag, COUNT(*) AS n, SUM(Value) AS total, AVG(Value) AS mean, MIN(Text) AS lo, MAX(Value) AS hi FROM numbers GROUP BY Flag ORDER BY total DESC LIMIT 1";
        var result = await Rows().QuerySql(sql, Columns).SingleAsync();
        const decimal total = 5M;
        const decimal mean = 2.5M;
        await Assert.That((bool)result["Flag"]!).IsFalse();
        await Assert.That(result["n"]).IsEqualTo((long)Two);
        await Assert.That(result["total"]).IsEqualTo(total);
        await Assert.That(result["mean"]).IsEqualTo(mean);
        await Assert.That(result["lo"]).IsEqualTo("2");
        await Assert.That(result["hi"]).IsEqualTo(Three);
        var groups = await Rows().QuerySql("SELECT Optional FROM numbers GROUP BY Optional", Columns).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(Two);
        await Assert.That(groups[0]["Optional"]).IsNull();
    }

    /// <summary>Checks composite keys and inference from projected columns.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompositeGroups()
    {
        const string sql = "SELECT Flag, Missing, COUNT(*) AS n FROM numbers GROUP BY Missing, Flag ORDER BY n DESC";
        var groups = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(groups.Length).IsEqualTo(Two);
        await Assert.That(groups[0]["n"]).IsEqualTo((long)Two);
        await Assert.That(groups[0]["Missing"]).IsNull();
        var inferred = await Rows().QuerySql("SELECT Flag, Missing, COUNT(*) AS n FROM numbers GROUP BY ALL ORDER BY n DESC", Columns).ToArrayAsync();
        await Assert.That(inferred[0]["n"]).IsEqualTo((long)Two);
        var distinct = await Rows().QuerySql("SELECT DISTINCT Flag, Missing FROM numbers", Columns).CountAsync();
        await Assert.That(distinct).IsEqualTo(Two);
        var grouped = await Rows().QuerySql("SELECT DISTINCT Flag FROM numbers GROUP BY Flag", Columns).CountAsync();
        await Assert.That(grouped).IsEqualTo(Two);
        var global = await Rows().QuerySql("SELECT DISTINCT COUNT(*) FROM numbers", Columns).SingleAsync();
        await Assert.That(global["COUNT(*)"]).IsEqualTo((long)Three);
    }

    /// <summary>Checks NULL and empty aggregate behavior.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyGroups()
    {
        var distinct = await Rows().QuerySql("SELECT COUNT(DISTINCT Flag) AS flags FROM numbers", Columns).SingleAsync();
        await Assert.That(distinct["flags"]).IsEqualTo((long)Two);
        var empty = await Rows().QuerySql("SELECT COUNT(*) AS n, SUM(Value) AS total FROM numbers WHERE Value > 3", Columns).SingleAsync();
        await Assert.That(empty["n"]).IsEqualTo(0L);
        await Assert.That(empty["total"]).IsNull();
        var counts = await Rows().QuerySql("SELECT COUNT(Optional), MAX(Text), MIN(Value) FROM numbers", Columns).SingleAsync();
        await Assert.That(counts["COUNT(Optional)"]).IsEqualTo(1L);
        await Assert.That(counts["MAX(Text)"]).IsEqualTo("3");
        await Assert.That(counts["MIN(Value)"]).IsEqualTo(1);
    }

    /// <summary>Rejects unsupported or ambiguous aggregate projections.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT COUNT(*) FROM numbers HAVING Value = 2")]
    [Arguments("SELECT Value FROM numbers HAVING Value > 1")]
    [Arguments("SELECT COUNT(DISTINCT *) FROM numbers")]
    [Arguments("SELECT SUM(Value) FILTER () FROM numbers")]
    [Arguments("SELECT SUM(Value) FILTER (WHERE) FROM numbers")]
    [Arguments("SELECT COUNT(*) FILTER Value = 1 FROM numbers")]
    [Arguments("SELECT COUNT(*) FILTER (Unknown = 1) FROM numbers")]
    [Arguments("SELECT COUNT(*) FILTER (SUM(Value) > 1) FROM numbers")]
    [Arguments("SELECT COUNT(*) FILTER (TRUE) FILTER (FALSE) FROM numbers")]
    [Arguments("SELECT SUM() + 1 FROM numbers")]
    [Arguments("SELECT MAX(SUM(Value)) FROM numbers")]
    [Arguments("SELECT Value + SUM(Value) FROM numbers")]
    [Arguments("SELECT SUM(*) FROM numbers")]
    [Arguments("SELECT Value, SUM(Value) FROM numbers")]
    [Arguments("SELECT COUNT(*) AS c, MAX(Value) AS C FROM numbers")]
    [Arguments("SELECT COUNT(*) FROM numbers ORDER BY Value")]
    public async Task InvalidAggregates(string sql) =>
        await Assert.That(() => Rows().QuerySql(sql, Columns)).Throws<FormatException>();

    /// <summary>Combines query and consumer cancellation during grouped and scalar deduplication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctSubscriptions()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string sql = "SELECT DISTINCT ON (Value % 2) Value FROM numbers ORDER BY Value DESC";
        var results = await Rows().QuerySql(sql, Columns, query.Token).ToArrayAsync(consumer.Token);
        await Assert.That(results.Length).IsEqualTo(Two);
        await Assert.That(results[0][ValueColumn]).IsEqualTo(Three);
        const string grouped = "SELECT DISTINCT Flag FROM numbers GROUP BY Flag LIMIT 1";
        var count = await Rows().QuerySql(grouped, Columns, query.Token).CountAsync(consumer.Token);
        await Assert.That(count).IsEqualTo(1);
    }

    /// <summary>Supplies unsorted input.</summary>
    /// <returns>Three distinct values.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Three;
        yield return Two;
    }
}
