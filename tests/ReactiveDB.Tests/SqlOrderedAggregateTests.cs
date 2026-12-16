// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises ordering within aggregate calls.</summary>
public sealed class SqlOrderedAggregateTests
{
    /// <summary>List output column.</summary>
    private const string ItemsColumn = "items";

    /// <summary>Values ordered by ascending key and descending secondary key.</summary>
    private static readonly object?[] MultiKey = ["n", "c", "b", "a"];

    /// <summary>Values ordered by descending key with nulls last.</summary>
    private static readonly object?[] Descending = ["a", "c", "b", "n"];

    /// <summary>Filtered values for the first group.</summary>
    private static readonly object?[] FirstGroup = ["a2", "a3"];

    /// <summary>Filtered values for the second group.</summary>
    private static readonly object?[] SecondGroup = ["b2", "b3"];

    /// <summary>Unique values sorted in descending order.</summary>
    private static readonly object?[] DistinctValues = [3, 2, 1];

    /// <summary>Equal-key values retain their multiplicity.</summary>
    private static readonly object?[] TiedValues = ["a", "a", "b"];

    /// <summary>Checks independent sort specifications and multiple sort keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MultipleKeysAndNullPlacement()
    {
        const string sql = "SELECT LIST(v ORDER BY k ASC NULLS FIRST, s DESC) AS items, LIST(v ORDER BY k DESC NULLS LAST, s DESC) AS descending"
            + " FROM (VALUES ('a', 2, 1), ('b', 1, 1), ('n', NULL, 3), ('c', 1, 2)) t(v, k, s)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await CheckOrderAsync((IReadOnlyList<object?>)row[ItemsColumn]!, MultiKey);
        await CheckOrderAsync((IReadOnlyList<object?>)row["descending"]!, Descending);
    }

    /// <summary>Orders endpoints while respecting null payloads and null sort keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedEndpoints()
    {
        const string sql = "SELECT FIRST(v ORDER BY k ASC) AS head, LAST(v ORDER BY k ASC) AS tail,"
            + " ANY_VALUE(v ORDER BY k ASC) AS chosen, FIRST(v ORDER BY k DESC NULLS FIRST) AS null_key"
            + " FROM (VALUES ('z', 3), (NULL, 1), ('a', 2), ('n', NULL)) t(v, k)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["head"]).IsNull();
        await Assert.That(row["tail"]).IsEqualTo("n");
        await Assert.That(row["chosen"]).IsEqualTo("a");
        await Assert.That(row["null_key"]).IsEqualTo("n");
    }

    /// <summary>Applies each local filter before sorting its own group.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilteredGroupsAreIndependent()
    {
        const string sql = "SELECT g, LIST(v ORDER BY k) FILTER (WHERE keep = TRUE) AS items"
            + " FROM (VALUES ('a', 'a3', 3, TRUE), ('b', 'b3', 3, TRUE), ('a', 'a1', 1, FALSE),"
            + " ('b', 'b1', 1, FALSE), ('a', 'a2', 2, TRUE), ('b', 'b2', 2, TRUE)) t(g, v, k, keep) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await CheckOrderAsync((IReadOnlyList<object?>)rows[0][ItemsColumn]!, FirstGroup);
        await CheckOrderAsync((IReadOnlyList<object?>)rows[1][ItemsColumn]!, SecondGroup);
    }

    /// <summary>Checks duplicate values under ordered distinct aggregation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctValuesAndExpressionKeys()
    {
        const string sql = "SELECT LIST(DISTINCT i ORDER BY i DESC) AS items FROM (VALUES (2), (1), (2), (3), (1)) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await CheckOrderAsync((IReadOnlyList<object?>)row[ItemsColumn]!, DistinctValues);
    }

    /// <summary>Preserves duplicates with equal sort keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TiesPreserveMultiplicity()
    {
        const string sql = "SELECT LIST(v ORDER BY k + 1) AS items FROM (VALUES ('b', 2), ('a', 1), ('a', 1)) t(v, k)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await CheckOrderAsync((IReadOnlyList<object?>)row[ItemsColumn]!, TiedValues);
    }

    /// <summary>Checks element order without relying on collection equivalence.</summary>
    /// <param name="actual">Actual result.</param>
    /// <param name="expected">Expected sequence.</param>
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
