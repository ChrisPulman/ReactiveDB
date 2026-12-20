// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks position aggregation.</summary>
public sealed class BitStringAggregateTests
{
    /// <summary>Checks range inference, explicit bounds and grouping.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Positions()
    {
        await GroupingAssertions.CheckAsync("SELECT bitstring_agg(v), bitstring_agg(DISTINCT v, -2, 4) FROM (VALUES (-1),(1),(1),(NULL)) t(v)", [[BitString.Parse("101"), BitString.Parse("0101000")]]);
        await GroupingAssertions.CheckAsync("SELECT bitstring_agg(v) FROM (VALUES (NULL)) t(v)", [[null]]);
        await GroupingAssertions.CheckAsync("SELECT bitstring_agg(v, 0, 3) FROM (VALUES (NULL)) t(v)", [[null]]);
        await GroupingAssertions.CheckAsync(
            "SELECT k, bitstring_agg(v) FROM (VALUES ('a',1),('a',3),('b',2)) t(k,v) GROUP BY k ORDER BY k",
            [["a", BitString.Parse("101")], ["b", BitString.Parse("1")]]);
        await GroupingAssertions.CheckAsync("SELECT bitstring_agg(i) FROM range(3) t(i)", [[BitString.Parse("111")]]);
        await GroupingAssertions.CheckAsync("SELECT bitstring_agg(v) FILTER (WHERE v > 1) FROM (VALUES (1),(3),(5)) t(v)", [[BitString.Parse("101")]]);
        await GroupingAssertions.CheckAsync("SELECT bitstring_agg(v, 0, 3) FROM (VALUES (0),(3)) t(v)", [[BitString.Parse("1001")]]);
    }

    /// <summary>Rejects invalid arguments, types and ranges.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT bitstring_agg(1,2)",
            "SELECT bitstring_agg(1,NULL,2)",
            "SELECT bitstring_agg(1,0,NULL)",
            "SELECT bitstring_agg(1,2,1)",
            "SELECT bitstring_agg(1,0,2147483647)",
            "SELECT bitstring_agg(1.5)",
            "SELECT bitstring_agg(1,2,4)",
            "SELECT bitstring_agg(5,2,4)",
            "SELECT bitstring_agg(v) FROM (VALUES (-2147483648),(2147483647)) t(v)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
