// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks list handling across the scalar and streaming query stages.</summary>
public sealed class ListProjectionTests
{
    /// <summary>Expected test value 4.</summary>
    private const int Four = 4;

    /// <summary>Expected test value 2L.</summary>
    private const long Second = 2L;

    /// <summary>Expected test value 2.</summary>
    private const int Two = 2;

    /// <summary>Expected test value 3.</summary>
    private const int Three = 3;

    /// <summary>Expected test value 5.</summary>
    private const int Five = 5;

    /// <summary>Exercises nested indexing, length and null list operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarOperations()
    {
        await GroupingAssertions.CheckAsync("SELECT [1, 2][1], [[3], [4]][2][-1], length([1, NULL]), array_length([], 1)", [[1, Four, Second, 0]]);
        await GroupingAssertions.CheckAsync("SELECT list_count(NULL), list_reverse(NULL), array_length(NULL), array_length(NULL, 1), array_length([1], NULL)", [[null, null, null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT list_position([NULL, 1], 1), array_contains([1], NULL), list_contains([1], 2), list_extract(NULL, 1), [1][NULL]", [[Two, null, false, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT list_concat(NULL, [2])[1], list_append(NULL, 3)[1], list_prepend(4, NULL)[1], list_value()[1]", [[Two, Three, Four, null]]);
    }

    /// <summary>Verifies alignment, position reset and literal handling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Positions()
    {
        const string literal = "unnest()";
        const string sql = "SELECT unnest(l) + 1 AS n, generate_subscripts(l, 1) AS i, 'unnest()' AS s FROM (VALUES ([1, 2]), ([]), (NULL), ([4])) t(l)";
        await GroupingAssertions.CheckAsync(sql, [[Two, 1L, literal], [Three, Second, literal], [Five, 1L, literal]]);
        await GroupingAssertions.CheckAsync("SELECT 'unnest([1])' AS text", [["unnest([1])"]]);
        await GroupingAssertions.CheckAsync("SELECT DISTINCT unnest([1, 1, 2]) AS n ORDER BY n OFFSET 1", [[Two]]);
        await GroupingAssertions.CheckAsync("SELECT DISTINCT ON (n) unnest([2, 2]) AS n", [[Two]]);
        await GroupingAssertions.CheckAsync("SELECT unnest([1, 2], recursive := false) AS v LIMIT 1", [[1]]);
        await GroupingAssertions.CheckAsync("SELECT unnest([1, 2]) AS v OFFSET 1", [[Two]]);
    }

    /// <summary>Checks content ordering, hash joins and grouped inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListKeys()
    {
        await GroupingAssertions.CheckAsync("SELECT [1] < [1, 2], [[2]] > [[1]], [NULL] = [NULL], list_contains([[1]], [1])", [[true, true, true, true]]);
        await GroupingAssertions.CheckAsync("SELECT a.i FROM (VALUES ([1], 1), ([2], 2)) a(k,i) JOIN (VALUES ([2])) b(k) ON a.k = b.k", [[Two]]);
        await GroupingAssertions.CheckAsync("SELECT unnest(items) AS n FROM (SELECT list(i) AS items FROM (VALUES (1),(2)) t(i)) l", [[1], [Two]]);
    }

    /// <summary>Exercises derived table expansion and independent joins.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableSources()
    {
        await GroupingAssertions.CheckAsync("SELECT * FROM unnest([1,2])", [[1], [Two]]);
        await GroupingAssertions.CheckAsync("SELECT v FROM unnest(list_value(1,2)) AS t(v) WHERE v > 1", [[Two]]);
        await GroupingAssertions.CheckAsync("SELECT a.v, b.w FROM unnest([1,2]) a(v) JOIN unnest([2,3]) b(w) ON a.v = b.w", [[Two, Two]]);
        await GroupingAssertions.CheckAsync("SELECT 'FROM unnest([4])' AS s", [["FROM unnest([4])"]]);
    }

    /// <summary>Verifies cancellation while an expanded input still has elements.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelDuringRead()
    {
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql("SELECT unnest([1,2]) AS value", query.Token);
        await using var cursor = rows.GetAsyncEnumerator(reader.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await reader.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Verifies a depth cap leaves deeper lists intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DepthCap()
    {
        const string sql = "SELECT unnest([[[1, 2]]], max_depth := 2) AS remaining";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = (IList)row["remaining"]!;
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsEqualTo(Two);
    }

    /// <summary>Rejects incompatible inputs and malformed expressions.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT unnest([1], bad)")]
    [Arguments("SELECT unnest([1], bad := 1)")]
    [Arguments("SELECT unnest([1], max_depth := 0)")]
    [Arguments("SELECT unnest([1], max_depth := 'no')")]
    [Arguments("SELECT unnest([1], recursive := 1)")]
    [Arguments("SELECT unnest([1], recursive := true, max_depth := 1)")]
    [Arguments("SELECT generate_subscripts([1])")]
    [Arguments("SELECT generate_subscripts([1], 2)")]
    [Arguments("SELECT unnest(1)")]
    [Arguments("SELECT unnest([1]) FROM (VALUES (1)) t(x) GROUP BY x")]
    [Arguments("SELECT unnest([1]) FROM (VALUES (1)) t(n) HAVING TRUE")]
    [Arguments("SELECT unnest([1]) FROM (VALUES (1)) t(n) QUALIFY TRUE")]
    [Arguments("SELECT unnest([1]) FROM (VALUES (1)) t(n) WINDOW w AS (ORDER BY n)")]
    [Arguments("SELECT list_extract(1, 1)")]
    [Arguments("SELECT list_extract()")]
    [Arguments("SELECT list_reverse(1, 2)")]
    [Arguments("SELECT list_reverse(1)")]
    [Arguments("SELECT [1, 2")]
    [Arguments("VALUES ([1)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Protects recursive traversal from cyclic mapped values and oversized literal nesting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestingLimits()
    {
        const int depth = 129;
        var sql = $"VALUES ({new string('[', depth)}1{new string(']', depth)})";
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
        var cycle = new object?[1];
        cycle[0] = cycle;
        var columns = new Dictionary<string, Func<int, object?>> { ["items"] = _ => cycle };
        var stream = Enumerable.Range(1, 1).ToAsyncEnumerable().QuerySql("SELECT unnest(items, recursive := true) FROM data", columns);
        await Assert.That(async () => await stream.ToArrayAsync()).Throws<FormatException>();
    }
}
