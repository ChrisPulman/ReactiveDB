// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list lambdas through SQL queries.</summary>
public sealed class ListLambdaTests
{
    /// <summary>Expected test value two.</summary>
    private const int Two = 2;

    /// <summary>Expected test value three.</summary>
    private const int Three = 3;

    /// <summary>Expected test value four.</summary>
    private const int Four = 4;

    /// <summary>Expected test value five.</summary>
    private const int Five = 5;

    /// <summary>Expected test value six.</summary>
    private const int Six = 6;

    /// <summary>Expected test value sixteen.</summary>
    private const int Sixteen = 16;

    /// <summary>Checks aliases, tuple arguments, explicit null seeds and unseeded positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Aliases()
    {
        const string sql = "SELECT list_apply([2], x -> x)[1], array_apply([2], (x,i) -> x+i)[1], "
            + "array_transform([1], lambda x: x)[1], array_filter([1], x -> true)[1], "
            + "array_reduce([1,2], (a,x,i) -> i), list_reduce([], lambda a,x: a, NULL)";
        await GroupingAssertions.CheckAsync(sql, [[Two, Three, 1, 1, Two, null]]);
    }

    /// <summary>Rejects invalid signatures, extra arguments and non-Boolean predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[]
        {
            "SELECT list_transform([], 1)",
            "SELECT list_transform([], lambda x,X: x)",
            "SELECT list_transform([], lambda x,y,z: x)",
            "SELECT list_reduce([], lambda x: x)",
            "SELECT list_filter([1], lambda x: x)",
            "SELECT list_filter([1], lambda x: true, 0)",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        const string empty = "SELECT list_reduce([], lambda a,x: a)";
        await Assert.That(async () => await snapshot.QuerySql(empty, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Tracks the captured column and excludes local names from implicit pivot grouping.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PivotCapture()
    {
        const string sql = "PIVOT (VALUES (1,1),(2,1)) t(k,n) ON list_transform([0], lambda x: x+k)[1] USING COUNT(*)";
        await GroupingAssertions.CheckAsync(sql, [[1, 1L, 1L]]);
    }

    /// <summary>Transforms and filters using one-based positions and the legacy syntax.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransformAndFilter()
    {
        const string sql = "SELECT list_extract(list_transform([1,2,3], lambda x, i: x + i), 1), "
            + "list_extract(list_transform([1,2,3], lambda x, i: x + i), 3), "
            + "list_extract(list_filter([1,2,3], lambda x, i: i > 1), 1), "
            + "list_extract(list_transform([1,2], x -> x + 1), 2)";
        await GroupingAssertions.CheckAsync(sql, [[Two, Six, Two, Three]]);
    }

    /// <summary>Reduces with and without an initial accumulator and with a position parameter.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Reduce()
    {
        const string sql = "SELECT list_reduce([1,2,3], lambda a, x: a + x), "
            + "list_reduce([1,2,3], lambda a, x: a + x, 10), "
            + "list_reduce([1,2,3], lambda a, x, i: a + i, 0)";
        await GroupingAssertions.CheckAsync(sql, [[Six, Sixteen, Six]]);
    }

    /// <summary>Resolves captured row columns and enclosing lambda parameters while respecting shadowing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaptureAndShadowing()
    {
        const string sql = "SELECT list_extract(list_transform(items, lambda x: x + offset), 2), "
            + "list_extract(list_extract(list_transform([1,2], lambda outer_value: "
            + "list_transform([3], lambda inner_value: outer_value + inner_value)), 2), 1), "
            + "list_extract(list_extract(list_transform([1], lambda x: list_transform([5], lambda x: x)), 1), 1) "
            + "FROM (VALUES ([1,2], 3)) t(items, offset)";
        await GroupingAssertions.CheckAsync(sql, [[Five, Five, Five]]);
    }

    /// <summary>Preserves null elements and excludes false or unknown filter results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullElementsAndPredicates()
    {
        const string sql = "SELECT list_extract(list_transform([1,NULL,3], lambda x: x + 1), 2), "
            + "list_count(list_filter([1,NULL,3], lambda x: x > 1)), "
            + "list_extract(list_filter([1,NULL,3], lambda x: x > 1), 1), "
            + "list_count(list_filter([1,2], lambda x: NULL))";
        await GroupingAssertions.CheckAsync(sql, [[null, 1, Three, 0]]);
    }

    /// <summary>Handles empty lists and null operands without invoking the lambda body.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullLists()
    {
        const string sql = "SELECT list_count(list_transform([], lambda x: x + 1)), "
            + "list_count(list_filter([], lambda x: x > 1)), "
            + "list_reduce([], lambda a, x: a + x, 4), "
            + "list_transform(NULL, lambda x: x), list_filter(NULL, lambda x: x > 1), "
            + "list_reduce(NULL, lambda a, x: a + x, 4)";
        await GroupingAssertions.CheckAsync(sql, [[0, 0, Four, null, null, null]]);
    }
}
