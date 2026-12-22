// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded min and max results for grouped SQL inputs.</summary>
public sealed class RankedExtremaGroupedTests
{
    /// <summary>Input includes duplicate values, a null and an all-null group.</summary>
    private const string Source = " FROM (VALUES ('a',5),('a',1),('a',1),('a',NULL),('b',3),('b',2),('c',NULL)) t(g,v)";

    /// <summary>Group column.</summary>
    private const string Group = "g";

    /// <summary>Two smallest values.</summary>
    private const string Low = "lo";

    /// <summary>Two largest values.</summary>
    private const string High = "hi";

    /// <summary>Smallest value list.</summary>
    private const string OneLow = "one_lo";

    /// <summary>Largest value list.</summary>
    private const string OneHigh = "one_hi";

    /// <summary>All ascending values.</summary>
    private const string AllLow = "all_lo";

    /// <summary>All descending values.</summary>
    private const string AllHigh = "all_hi";

    /// <summary>Checks duplicates, ordering, null removal and limits both smaller and larger than each group.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GroupsProduceOrderedLists()
    {
        const int two = 2;
        const int three = 3;
        const int five = 5;
        const string select = "SELECT g, min(v,2) AS lo, max(v,2) AS hi, min(v,1) AS one_lo, max(v,1) AS one_hi, min(v,10) AS all_lo, max(v,10) AS all_hi";
        var rows = await new Database().Current.QuerySql($"{select}{Source} GROUP BY g ORDER BY g", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(three);
        await Assert.That(rows[0][Group]).IsEqualTo("a");
        await ListEquals(rows[0][Low], [1, 1]);
        await ListEquals(rows[0][High], [five, 1]);
        await ListEquals(rows[0][OneLow], [1]);
        await ListEquals(rows[0][OneHigh], [five]);
        await ListEquals(rows[0][AllLow], [1, 1, five]);
        await ListEquals(rows[0][AllHigh], [five, 1, 1]);

        await Assert.That(rows[1][Group]).IsEqualTo("b");
        await ListEquals(rows[1][Low], [two, three]);
        await ListEquals(rows[1][High], [three, two]);
        await ListEquals(rows[1][OneLow], [two]);
        await ListEquals(rows[1][OneHigh], [three]);
        await ListEquals(rows[1][AllLow], [two, three]);
        await ListEquals(rows[1][AllHigh], [three, two]);

        await Assert.That(rows[two][Group]).IsEqualTo("c");
        await Assert.That(rows[two][Low]).IsNull();
        await Assert.That(rows[two][High]).IsNull();
        await Assert.That(rows[two][OneLow]).IsNull();
        await Assert.That(rows[two][OneHigh]).IsNull();
        await Assert.That(rows[two][AllLow]).IsNull();
        await Assert.That(rows[two][AllHigh]).IsNull();
    }

    /// <summary>Empty grouped input produces no groups; global empty input returns null extrema.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyInput()
    {
        var snapshot = new Database().Current;
        var grouped = await snapshot.QuerySql($"SELECT g, min(v,1), max(v,1){Source} WHERE FALSE GROUP BY g", CancellationToken.None).ToArrayAsync();
        await Assert.That(grouped.Length).IsEqualTo(0);
        var row = await snapshot.QuerySql($"SELECT min(v,1) AS lo, max(v,1) AS hi{Source} WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(row[Low]).IsNull();
        await Assert.That(row[High]).IsNull();
    }

    /// <summary>Checks list shape and element order.</summary>
    /// <param name="value">SQL aggregate result.</param>
    /// <param name="expected">Expected ordered elements.</param>
    /// <returns>A task representing the asynchronous verification.</returns>
    private static async Task ListEquals(object? value, int[] expected)
    {
        var list = (IReadOnlyList<object?>)value!;
        await Assert.That(list.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(list[index]).IsEqualTo(expected[index]);
        }
    }
}
