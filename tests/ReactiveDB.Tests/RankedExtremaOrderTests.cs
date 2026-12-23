// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema ordering and stable aggregate-local tie resolution.</summary>
public sealed class RankedExtremaOrderTests
{
    /// <summary>The selected list width.</summary>
    private const int Selected = 3;

    /// <summary>Checks ranked values stay sorted while local ordering controls equal signed-zero payloads.</summary>
    /// <param name="function">Minimum or maximum ranked aggregate.</param>
    /// <param name="direction">Tie-breaking input order.</param>
    /// <param name="first">Expected best value.</param>
    /// <param name="firstZeroBits">Expected first zero representation.</param>
    /// <param name="secondZeroBits">Expected second zero representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("min", "ASC", -2D, long.MinValue, 0L)]
    [Arguments("min", "DESC", -2D, 0L, long.MinValue)]
    [Arguments("max", "ASC", 2D, long.MinValue, 0L)]
    [Arguments("max", "DESC", 2D, 0L, long.MinValue)]
    public async Task SignedZeroTies(string function, string direction, double first, long firstZeroBits, long secondZeroBits)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE inputs (id INTEGER, v DOUBLE)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO inputs VALUES (1,CAST('-0' AS DOUBLE)),(2,0e0),(3,2e0),(4,-2e0),(5,NULL)", token);
        var row = await db.Current.QuerySql($"SELECT {function}(v,3 ORDER BY id {direction}) AS ranked FROM inputs", token).SingleAsync();
        var values = SqlList.List(row["ranked"]!);
        await Assert.That(values.Count).IsEqualTo(Selected);
        await Assert.That(values[0]).IsEqualTo(first);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)values[1]!)).IsEqualTo(firstZeroBits);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)values[2]!)).IsEqualTo(secondZeroBits);
    }

    /// <summary>Ranked arg-extrema expose tie ordering through distinct labels independently of the numeric payload.</summary>
    /// <param name="function">Ranked argument aggregate.</param>
    /// <param name="expected">Expected best label.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("arg_min", "lowest")]
    [Arguments("arg_max", "highest")]
    public async Task ArgumentTiesFollowLocalOrder(string function, string expected)
    {
        var sql = $"SELECT {function}(label,v,3 ORDER BY label DESC) AS ranked FROM (VALUES ('a',0),('b',0),('highest',2),('lowest',-2),('ignored',NULL)) t(label,v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var values = SqlList.List(row["ranked"]!);
        await Assert.That(values.Count).IsEqualTo(Selected);
        await Assert.That(values[0]).IsEqualTo(expected);
        await Assert.That(values[1]).IsEqualTo("b");
        await Assert.That(values[2]).IsEqualTo("a");
    }
}
