// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies bounded completed group sorting against complete ordered results.</summary>
public sealed class GroupedTopNTests
{
    /// <summary>Input cardinality large enough to exercise stable ties.</summary>
    private const int Rows = 64;

    /// <summary>Small retained page size.</summary>
    private const int Page = 3;

    /// <summary>Input bindings with a nullable grouping key.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    { ["k"] = static value => value == 0 ? null : value };

    /// <summary>Bounded and complete sorts produce identical pages, including overflow-sized prefixes.</summary>
    /// <param name="order">Ordering keys.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="offset">Page offset.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("n DESC", Page, 1)]
    [Arguments("k ASC NULLS FIRST", Page, 0)]
    [Arguments("k DESC NULLS LAST", Page, Page)]
    [Arguments("n, k DESC", Page, 1)]
    [Arguments("k", 0, 0)]
    [Arguments("k", Page, Rows)]
    [Arguments("k", int.MaxValue, Page)]
    [Arguments("k", int.MaxValue, int.MaxValue)]
    [Arguments("k", Rows, 0)]
    public async Task PageMatchesReference(string order, int limit, int offset)
    {
        const string projection = "SELECT k, COUNT(*) AS n FROM data GROUP BY k ORDER BY ";
        var reference = await Enumerable.Range(0, Rows).ToAsyncEnumerable().QuerySql(projection + order, Columns).ToArrayAsync();
        var actual = await Enumerable.Range(0, Rows).ToAsyncEnumerable().QuerySql($"{projection}{order} LIMIT {limit} OFFSET {offset}", Columns).ToArrayAsync();
        var count = offset >= reference.Length ? 0 : Math.Min(limit, reference.Length - offset);
        await Assert.That(actual.Length).IsEqualTo(count);
        for (var index = 0; index < count; index++)
        {
            await Assert.That(actual[index]["k"]).IsEqualTo(reference[offset + index]["k"]);
        }
    }

    /// <summary>Only the requested prefix remains retained even after many discarded groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetentionAndStableTies()
    {
        var top = new SqlGroupTopN([new("n", false, false), new("k", false, false)], Page, 1, CancellationToken.None);
        for (var index = Rows; index > 0; index--)
        {
            top.Add(new() { ["n"] = 1, ["k"] = index });
            await Assert.That(top.Count <= Page + 1).IsTrue();
        }

        var ordered = top.Finish();
        await Assert.That(ordered.Count).IsEqualTo(Page + 1);
        for (var index = 0; index < ordered.Count; index++)
        {
            await Assert.That(ordered[index]["k"]).IsEqualTo(index + 1);
        }

        var ties = new SqlGroupTopN([new("n", false, false)], Page, 0, CancellationToken.None);
        for (var index = 0; index < Rows; index++)
        {
            ties.Add(new() { ["n"] = 1, ["k"] = index });
        }

        var stable = ties.Finish();
        await Assert.That(stable.Count).IsEqualTo(Page);
        for (var index = 0; index < stable.Count; index++)
        {
            await Assert.That(stable[index]["k"]).IsEqualTo(index);
        }

        var empty = new SqlGroupTopN([new("n", false, false)], 0, Page, CancellationToken.None);
        empty.Add(new() { ["n"] = 1 });
        await Assert.That(empty.Count).IsEqualTo(0);
        await Assert.That(empty.Finish().Count).IsEqualTo(0);
        var large = new SqlGroupTopN([new("n", false, false)], int.MaxValue, Page, CancellationToken.None);
        large.Add(new() { ["n"] = 1 });
        await Assert.That(large.Count).IsEqualTo(1);
        await Assert.That(large.Finish().Count).IsEqualTo(1);
        await Assert.That(top.Count).IsEqualTo(0);
        await Assert.That(top.Finish().Count).IsEqualTo(0);
    }

    /// <summary>Rejects malformed internal bounds and observes cancellation before retaining or publishing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GuardsAndCancellation()
    {
        SqlOrder[] order = [new("n", false, false)];
        await Assert.That(static () => new SqlGroupTopN(null!, 1, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SqlGroupTopN([], 1, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new SqlGroupTopN(order, -1, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new SqlGroupTopN(order, 1, -1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        using var cancellation = new CancellationTokenSource();
        var top = new SqlGroupTopN(order, 1, 0, cancellation.Token);
        await Assert.That(() => top.Add(null!)).Throws<ArgumentNullException>();
        top.Add(new() { ["n"] = 1 });
        await cancellation.CancelAsync();
        await Assert.That(() => top.Add(new() { ["n"] = 0 })).Throws<OperationCanceledException>();
        await Assert.That(() => top.Finish()).Throws<OperationCanceledException>();
        await Assert.That(async () => await Enumerable.Range(0, Rows).ToAsyncEnumerable()
            .QuerySql("SELECT k, COUNT(*) AS n FROM data GROUP BY k ORDER BY n LIMIT 1", Columns, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Generated aliases are evaluated once per completed group, including discarded groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedAggregateOrdering()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE s", token);
        var rows = await database.ExecuteReturningAsync(
            "SELECT i, COUNT(*) AS n, nextval('s') AS v FROM range(64) t(i) GROUP BY i ORDER BY v DESC LIMIT 3 OFFSET 1",
            token);
        await Assert.That(rows.Count).IsEqualTo(Page);
        await Assert.That(rows[0]["v"]).IsEqualTo((long)Rows - 1);
        await Assert.That(rows[Page - 1]["v"]).IsEqualTo((long)Rows - Page);
        var current = await database.Current.QuerySql("SELECT currval('s') AS v", token).ToArrayAsync();
        await Assert.That(current[0]["v"]).IsEqualTo((long)Rows);
        var global = await database.Current.QuerySql("SELECT COUNT(*) AS n FROM range(64) ORDER BY n LIMIT 1", token).ToArrayAsync();
        await Assert.That(global[0]["n"]).IsEqualTo((long)Rows);
    }

    /// <summary>Grouping sets and HAVING feed the same bounded final output consumer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupingSetsAndHaving()
    {
        var database = new Database();
        var token = CancellationToken.None;
        const string sql = "SELECT i, COUNT(*) AS n FROM range(64) t(i) GROUP BY GROUPING SETS ((i), ()) HAVING COUNT(*) > 0 ORDER BY n DESC, i NULLS FIRST";
        var reference = await database.Current.QuerySql(sql, token).ToArrayAsync();
        var actual = await database.Current.QuerySql($"{sql} LIMIT 3 OFFSET 1", token).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(Page);
        for (var index = 0; index < Page; index++)
        {
            await Assert.That(actual[index]["i"]).IsEqualTo(reference[index + 1]["i"]);
        }
    }
}
