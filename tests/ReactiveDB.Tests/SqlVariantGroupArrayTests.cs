// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises variant array aggregation through SQL.</summary>
public sealed class SqlVariantGroupArrayTests
{
    /// <summary>Aggregate output column.</summary>
    private const string ItemsColumn = "items";

    /// <summary>The second sample value.</summary>
    private const int SecondValue = 2;

    /// <summary>Collects mixed variant payloads and SQL nulls in a global aggregate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobalMixedValues()
    {
        const string sql = "SELECT variant_group_array(v) AS items FROM "
            + "(VALUES (CAST(1 AS VARIANT)), (CAST('text' AS VARIANT)), (NULL), (CAST(TRUE AS VARIANT))) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await CheckItemsAsync(row[ItemsColumn], [1, "text", null, true]);
    }

    /// <summary>Orders observations within a single aggregate before freezing the array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedValues()
    {
        const string sql = "SELECT variant_group_array(v ORDER BY k) AS items FROM (VALUES (2,1),(1,2),(3,NULL)) t(k,v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ItemsColumn]?.ToString()).IsEqualTo("[2,1,null]");
    }

    /// <summary>Collects each group independently, including repeated and null values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedValues()
    {
        const string sql = "SELECT g, variant_group_array(v) AS items FROM "
            + "(VALUES ('a',1), ('b',2), ('a',NULL), ('b',2), ('a',1)) t(g,v) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int groups = 2;
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0]["g"]).IsEqualTo("a");
        await Assert.That(rows[1]["g"]).IsEqualTo("b");
        await CheckItemsAsync(rows[0][ItemsColumn], [1, null, 1]);
        await CheckItemsAsync(rows[1][ItemsColumn], [SecondValue, SecondValue]);
    }

    /// <summary>Applies distinctness and filters before collecting values, including null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctAndFilter()
    {
        const string sql = "SELECT variant_group_array(DISTINCT v) AS unique_items, "
            + "variant_group_array(v) FILTER (WHERE keep) AS kept, "
            + "variant_group_array(v) FILTER (WHERE FALSE) AS none FROM "
            + "(VALUES (1,TRUE), (1,FALSE), (2,TRUE), (NULL,TRUE), (NULL,FALSE)) t(v,keep)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await CheckItemsAsync(row["unique_items"], [1, SecondValue, null]);
        await CheckItemsAsync(row["kept"], [1, SecondValue, null]);
        await Assert.That(row["none"]).IsNull();
    }

    /// <summary>An empty global input produces SQL null rather than an empty array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInput()
    {
        var row = await new Database().Current.QuerySql("SELECT variant_group_array(i) AS items FROM range(0) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(row[ItemsColumn]).IsNull();
    }

    /// <summary>Rejects calls without exactly one argument.</summary>
    /// <param name="sql">Malformed SQL statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT variant_group_array()")]
    [Arguments("SELECT variant_group_array(1,2)")]
    public async Task InvalidArity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks array membership and multiplicity without assuming an aggregate order.</summary>
    /// <param name="result">The aggregate result.</param>
    /// <param name="expected">Expected payloads.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckItemsAsync(object? result, object?[] expected)
    {
        await Assert.That(result is Variant).IsTrue();
        var variant = (Variant)result!;
        await Assert.That(variant.Type).IsEqualTo("ARRAY");
        var items = (IReadOnlyList<object?>)variant.Value!;
        await Assert.That(items.Count).IsEqualTo(expected.Length);
        foreach (var value in expected)
        {
            var actualCount = 0;
            var expectedCount = 0;
            foreach (var item in items)
            {
                if (Equals(item, value))
                {
                    actualCount++;
                }
            }

            foreach (var item in expected)
            {
                if (Equals(item, value))
                {
                    expectedCount++;
                }
            }

            await Assert.That(actualCount).IsEqualTo(expectedCount);
        }
    }
}
