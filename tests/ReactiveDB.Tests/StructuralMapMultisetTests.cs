// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks mixed-type maps under multiset intersection and difference.</summary>
public sealed class StructuralMapMultisetTests
{
    /// <summary>Projected map column.</summary>
    private const string Item = "item";

    /// <summary>Number of entries in the first map.</summary>
    private const int Pair = 2;

    /// <summary>Key in the second map.</summary>
    private const long ThirdKey = 3L;

    /// <summary>Left input has three copies of one map and two of another.</summary>
    private const string Left = "SELECT item FROM (SELECT CAST(MAP([1,2], [10,NULL]) AS MAP(INTEGER, INTEGER)) AS item FROM range(3) "
        + "UNION ALL SELECT CAST(MAP([3], [30]) AS MAP(INTEGER, INTEGER)) AS item FROM range(2)) l";

    /// <summary>Right input has two and one copies of the same maps at wider types.</summary>
    private const string Right = "SELECT item FROM (SELECT CAST(MAP([1,2], [10,NULL]) AS MAP(BIGINT, DOUBLE)) AS item FROM range(2) "
        + "UNION ALL SELECT CAST(MAP([3], [30]) AS MAP(BIGINT, DOUBLE)) AS item FROM range(1)) r";

    /// <summary>First map value.</summary>
    private const double FirstValue = 10D;

    /// <summary>Second map value.</summary>
    private const double SecondValue = 30D;

    /// <summary>Counts equal structures after key and value promotion, preserving duplicate multiplicities.</summary>
    /// <param name="operation">Multiset operation.</param>
    /// <param name="firstCount">Expected copies of the first map.</param>
    /// <param name="secondCount">Expected copies of the second map.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERSECT ALL", 2, 1)]
    [Arguments("EXCEPT ALL", 1, 1)]
    public async Task PromotesBeforeCountingMapOccurrences(string operation, int firstCount, int secondCount)
    {
        var db = new Database();
        var sql = $"{Left} {operation} {Right}";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(firstCount + secondCount);
        var first = 0;
        var second = 0;
        foreach (var row in rows)
        {
            var map = (SqlMap)row[Item]!;
            await Assert.That(map[0].Key).IsTypeOf<long>();
            await Assert.That(map[0].Value).IsTypeOf<double>();
            if ((long)map[0].Key == 1L)
            {
                first++;
                await Assert.That(map.Count).IsEqualTo(Pair);
                await Assert.That(map[0].Value).IsEqualTo(FirstValue);
                await Assert.That(map[1].Key).IsEqualTo((long)Pair);
                await Assert.That(map[1].Value).IsNull();
            }
            else
            {
                second++;
                await Assert.That(map[0].Key).IsEqualTo(ThirdKey);
                await Assert.That(map[0].Value).IsEqualTo(SecondValue);
            }
        }

        await Assert.That(first).IsEqualTo(firstCount);
        await Assert.That(second).IsEqualTo(secondCount);
        var schema = await db.Current.QuerySql($"DESCRIBE SELECT item FROM ({sql}) result WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("MAP(BIGINT, DOUBLE)");
    }

    /// <summary>Nested list values are promoted before duplicate counting.</summary>
    /// <param name="operation">Multiset operation.</param>
    /// <param name="expected">Expected number of maps.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERSECT ALL", 1)]
    [Arguments("EXCEPT ALL", 1)]
    public async Task PromotesNestedListValues(string operation, int expected)
    {
        var sql = "SELECT CAST(MAP([1], [[2,NULL]]) AS MAP(INTEGER, INTEGER[])) AS item FROM range(2) "
            + $"{operation} SELECT CAST(MAP([1], [[2,NULL]]) AS MAP(BIGINT, BIGINT[])) AS item FROM range(1)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        var map = (SqlMap)rows[0][Item]!;
        await Assert.That(map[0].Key).IsEqualTo(1L);
        var list = (IList)map[0].Value!;
        await Assert.That(list[0]).IsEqualTo((long)Pair);
        await Assert.That(list[1]).IsNull();
    }

    /// <summary>Null map values also use bag counts after type reconciliation.</summary>
    /// <param name="operation">Multiset operation.</param>
    /// <param name="expected">Expected number of null rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERSECT ALL", 2)]
    [Arguments("EXCEPT ALL", 1)]
    public async Task CountsNullMaps(string operation, int expected)
    {
        var sql = $"SELECT CAST(NULL AS MAP(INTEGER, INTEGER)) AS item FROM range(3) {operation} SELECT CAST(NULL AS MAP(BIGINT, DOUBLE)) AS item FROM range(2)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
        foreach (var row in rows)
        {
            await Assert.That(row[Item]).IsNull();
        }
    }
}
