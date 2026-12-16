// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregates that retain nulls, input order or Boolean outcomes.</summary>
public sealed class SqlCollectionAggregateTests
{
    /// <summary>Collected output column.</summary>
    private const string ItemsColumn = "items";

    /// <summary>Expected items with duplicates.</summary>
    private static readonly object?[] Items = ["b", null, "a", "b", null];

    /// <summary>Expected unique items.</summary>
    private static readonly object?[] Unique = ["b", null, "a"];

    /// <summary>Even group.</summary>
    private static readonly object?[] Even = [0L, 2L];

    /// <summary>Odd group.</summary>
    private static readonly object?[] Odd = [1L, 3L];

    /// <summary>Checks the difference between first, last and first non-null values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EndpointsRespectNullsAndFilters()
    {
        const string sql = "SELECT first(v) AS f, last(v) AS l, arbitrary(v) AS a, any_value(v) AS chosen,"
            + " first(v) FILTER (v IS NOT NULL) AS start_value, last(v) FILTER (v IS NOT NULL) AS end_value"
            + " FROM (VALUES (NULL), ('z'), ('a'), (NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["f"]).IsNull();
        await Assert.That(row["l"]).IsNull();
        await Assert.That(row["a"]).IsNull();
        await Assert.That(row["chosen"]).IsEqualTo("z");
        await Assert.That(row["start_value"]).IsEqualTo("z");
        await Assert.That(row["end_value"]).IsEqualTo("a");
    }

    /// <summary>Checks list order, distinct null retention and empty filters.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ListRetainsNulls()
    {
        const string sql = "SELECT list(v) AS items, array_agg(DISTINCT v) AS unique_items, list(v) FILTER (FALSE) AS missing"
            + " FROM (VALUES ('b'), (NULL), ('a'), ('b'), (NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var items = (IReadOnlyList<object?>)row[ItemsColumn]!;
        var distinct = (IReadOnlyList<object?>)row["unique_items"]!;
        await CheckOrderAsync(items, Items);
        await CheckOrderAsync(distinct, Unique);
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Checks series inputs and independent list state per group.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ListsAreIndependentAcrossGroups()
    {
        const string sql = "SELECT i % 2 AS parity, list(i) AS items FROM range(4) t(i) GROUP BY ALL ORDER BY parity";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await CheckOrderAsync((IReadOnlyList<object?>)rows[0][ItemsColumn]!, Even);
        await CheckOrderAsync((IReadOnlyList<object?>)rows[1][ItemsColumn]!, Odd);
    }

    /// <summary>Aggregates nullable Boolean expressions over a series.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BooleanPredicates()
    {
        const string sql = "SELECT bool_and(i > 0) AS every, bool_or(i > 0) AS some, bool_and(i > 0 OR NULL) AS eligible,"
            + " bool_or(i = NULL) AS missing FROM range(4) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["every"]!).IsFalse();
        await Assert.That((bool)row["some"]!).IsTrue();
        await Assert.That((bool)row["eligible"]!).IsTrue();
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Preserves input order for descending series.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DescendingSeries()
    {
        const long expected = 5;
        const string sql = "SELECT first(i) AS head, last(i) AS tail, any_value(i) AS chosen FROM range(5, 0, -1) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["head"]).IsEqualTo(expected);
        await Assert.That(row["tail"]).IsEqualTo(1L);
        await Assert.That(row["chosen"]).IsEqualTo(expected);
    }

    /// <summary>Checks each list element in order.</summary>
    /// <param name="actual">Actual values.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>The test task.</returns>
    private static async Task CheckOrderAsync(IReadOnlyList<object?> actual, object?[] expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }
}
