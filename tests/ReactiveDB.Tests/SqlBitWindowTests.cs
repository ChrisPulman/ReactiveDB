// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed bit and integer reductions over ordered window frames.</summary>
public sealed class SqlBitWindowTests
{
    /// <summary>Checks null skipping, partition isolation and stable cumulative snapshots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedCumulativePartitions()
    {
        const string sql = "SELECT BIT_AND(v) OVER w, BIT_OR(v) OVER w, BIT_XOR(v) OVER w"
            + " FROM (VALUES (1,'a',NULL),(2,'a',CAST('10101' AS BIT)),"
            + " (3,'a',CAST('11000' AS BIT)),(4,'b',NULL),(5,'b',CAST('00111' AS BIT))) t(id,g,v)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) ORDER BY id";
        var first = BitString.Parse("10101");
        var other = BitString.Parse("00111");
        await GroupingAssertions.CheckAsync(
            sql,
            [[null, null, null], [first, first, first],
             [BitString.Parse("10000"), BitString.Parse("11101"), BitString.Parse("01101")],
             [null, null, null], [other, other, other]]);
    }

    /// <summary>Checks that packed accumulators discard values leaving a sliding frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedSlidingFrames()
    {
        const string sql = "SELECT BIT_AND(v) OVER w, BIT_OR(v) OVER w, BIT_XOR(v) OVER w"
            + " FROM (VALUES (1,CAST('10101' AS BIT)),(2,NULL),(3,CAST('11000' AS BIT)),"
            + " (4,CAST('00111' AS BIT))) t(id,v)"
            + " WINDOW w AS (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) ORDER BY id";
        var first = BitString.Parse("10101");
        var second = BitString.Parse("11000");
        await GroupingAssertions.CheckAsync(
            sql,
            [[first, first, first], [first, first, first], [second, second, second],
             [BitString.Parse("00000"), BitString.Parse("11111"), BitString.Parse("11111")]]);
    }

    /// <summary>Checks integer reductions retain their types across null and partition boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerSlidingPartitions()
    {
        const int six = 6;
        const int three = 3;
        const int two = 2;
        const int seven = 7;
        const int five = 5;
        const string sql = "SELECT BIT_AND(v) OVER w, BIT_OR(v) OVER w, BIT_XOR(v) OVER w"
            + " FROM (VALUES (1,'a',NULL),(2,'a',6),(3,'a',3),(4,'a',NULL),"
            + " (5,'a',NULL),(6,'b',5)) t(id,g,v)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) ORDER BY id";
        await GroupingAssertions.CheckAsync(
            sql,
            [[null, null, null], [six, six, six], [two, seven, five],
             [three, three, three], [null, null, null], [five, five, five]]);
    }
}
