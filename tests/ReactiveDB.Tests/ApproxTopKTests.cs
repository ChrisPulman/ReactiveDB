// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks approximate top-k SQL aggregate and list forms.</summary>
public sealed class ApproxTopKTests
{
    /// <summary>Two result slots.</summary>
    private const int Two = 2;

    /// <summary>Number of rows in the window test.</summary>
    private const int Three = 3;

    /// <summary>Exercises typed keys, nulls, limits and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Streams()
    {
        var token = CancellationToken.None;
        int?[] values = [1, Two, null, 1, Three, Two, Two];
        var rows = values.ToAsyncEnumerable();
        var ranked = await rows.ApproxTopKAsync(Two, token);
        await Assert.That(ranked![0]).IsEqualTo(Two);
        await Assert.That(ranked[1]).IsEqualTo(1);
        await Assert.That(await AsyncEnumerable.Empty<int>().ApproxTopKAsync(1, token)).IsNull();
        await Assert.That(async () => await rows.ApproxTopKAsync(0, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await rows.ApproxTopKAsync(int.MaxValue, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await rows.ApproxTopKAsync(1, new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Checks ranked candidates after repeated filter misses and late promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Promotions()
    {
        const int size = 10_000;
        var source = new int[size];
        for (var i = 0; i < size; i++)
        {
            source[i] = i < size / Two ? i % Three : size;
        }

        var result = await source.ToAsyncEnumerable().ApproxTopKAsync(1, CancellationToken.None);
        await Assert.That(result![0]).IsEqualTo(size);
    }

    /// <summary>Reads an independent limit for each group and skips null observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupLimits()
    {
        const string sql = "SELECT k, approx_top_k(v,k) AS ranked FROM (VALUES (1,NULL),(1,2),(1,2),(1,3),(2,3),(2,4),(2,4)) t(k,v) GROUP BY k ORDER BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var one = (IReadOnlyList<object>)rows[0]["ranked"]!;
        var two = (IReadOnlyList<object>)rows[1]["ranked"]!;
        await Assert.That(one.Count).IsEqualTo(1);
        await Assert.That(one[0]).IsEqualTo(Two);
        await Assert.That(two.Count).IsEqualTo(Two);
        await Assert.That(two[1]).IsEqualTo(Three);
    }

    /// <summary>Checks frequency order, tie order, nulls and the result type.</summary>
    /// <param name="sql">Query producing the top values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT approx_top_k(v, 2) AS result FROM (VALUES ('b'),('a'),('a'),('b'),(NULL)) t(v)")]
    [Arguments("SELECT list_approx_top_k(['b','a','a','b',NULL], 2) AS result")]
    [Arguments("SELECT list_aggregate(['b','a','a','b',NULL], 'approx_top_k', 2) AS result")]
    public async Task FrequencyAndTies(string sql)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"] is IReadOnlyList<object>).IsTrue();
        var values = (IReadOnlyList<object>)row["result"]!;
        await Assert.That(values.Count).IsEqualTo(Two);
        await Assert.That(values[0]).IsEqualTo("a");
        await Assert.That(values[1]).IsEqualTo("b");
    }

    /// <summary>Returns null when there are no observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyInputs() => GroupingAssertions.CheckAsync(
        "SELECT approx_top_k(i, 2), approx_top_k(i, 2) FILTER (WHERE FALSE) FROM range(0) t(i)",
        [[null, null]]);

    /// <summary>Checks empty and null lists and all-null observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyLists() => GroupingAssertions.CheckAsync(
        "SELECT list_approx_top_k([],2), list_approx_top_k([NULL,NULL],2), list_approx_top_k(NULL,2), "
        + "list_aggregate([], 'approx_top_k',2), list_aggregate(NULL, 'approx_top_k',2)",
        [[null, null, null, null, null]]);

    /// <summary>Separates groups and applies DISTINCT and FILTER before ranking.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsDistinctAndFilter()
    {
        const string source = " FROM (VALUES ('a',1),('a',2),('a',2),('a',3),('b',3),('b',3),('b',4)) t(g,v) GROUP BY g ORDER BY g";
        await GroupingAssertions.CheckAsync(
            $"SELECT g, approx_top_k(v,2)[1], approx_top_k(DISTINCT v,2)[1], (approx_top_k(v,2) FILTER (WHERE v > 2))[1]{source}",
            [["a", Two, 1, Three], ["b", Three, Three, Three]]);
    }

    /// <summary>Recomputes a sliding frame, including an empty frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string first = "first_value";
        const string sql = "SELECT approx_top_k(v,1) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS first_value, "
            + "approx_top_k(v,1) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) AS previous "
            + "FROM (VALUES (1,'a'),(2,'b'),(3,'b')) t(i,v) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(((IReadOnlyList<object>)rows[0][first]!)[0]).IsEqualTo("a");
        await Assert.That(((IReadOnlyList<object>)rows[1][first]!)[0]).IsEqualTo("a");
        await Assert.That(((IReadOnlyList<object>)rows[Two][first]!)[0]).IsEqualTo("b");
        await Assert.That(rows[0]["previous"]).IsNull();
        await Assert.That(((IReadOnlyList<object>)rows[1]["previous"]!)[0]).IsEqualTo("a");
    }

    /// <summary>Checks direct range execution and promotion of frequent late values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RangeAndSkew()
    {
        await GroupingAssertions.CheckAsync("SELECT approx_top_k(i,1)[1] FROM range(3) t(i)", [[0L]]);
        const long winner = 99_999;
        const string sql = "SELECT approx_top_k(CASE WHEN i < 10000 THEN i ELSE 99999 END,1)[1] FROM range(15000) t(i)";
        await GroupingAssertions.CheckAsync(sql, [[winner]]);
    }

    /// <summary>Counts list-valued keys by their contents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListKeys() => GroupingAssertions.CheckAsync(
        "SELECT list_approx_top_k([[1,2],[3],[1,2]],1)[1][1], list_approx_top_k([[1,2],[3],[1,2]],1)[1][2]",
        [[1, Two]]);

    /// <summary>Accepts the inclusive limits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LimitBoundaries() => GroupingAssertions.CheckAsync(
        "SELECT list_approx_top_k([1],1)[1], list_aggregate([1], 'approx_top_k',999999)[1]",
        [[1, 1]]);

    /// <summary>Rejects invalid limits and argument counts.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT approx_top_k(i) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(i,1,2) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(*,1) FROM range(1)")]
    [Arguments("SELECT approx_top_k(i,0) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(i,-1) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(i,1000000) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(i,1.5) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(i,NULL) FROM range(1) t(i)")]
    [Arguments("SELECT approx_top_k(i,i) FROM range(1) t(i)")]
    [Arguments("SELECT list_approx_top_k([1])")]
    [Arguments("SELECT list_approx_top_k([1],0)")]
    [Arguments("SELECT list_approx_top_k([1],1000000)")]
    [Arguments("SELECT list_aggregate([1], 'approx_top_k')")]
    [Arguments("SELECT list_aggregate([1], 'approx_top_k',0)")]
    [Arguments("SELECT list_aggregate([1], 'approx_top_k',1,2)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
