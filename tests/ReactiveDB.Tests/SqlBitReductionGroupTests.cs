// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped reductions over packed SQL bit values.</summary>
public sealed class SqlBitReductionGroupTests
{
    /// <summary>Checks independent groups and partial trailing bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups()
    {
        const string sql = "SELECT k, bit_and(v), bit_or(v), bit_xor(v) FROM "
            + "(VALUES ('a',CAST('10101' AS BIT)),('a',CAST('11000' AS BIT)),"
            + "('b',CAST('001' AS BIT)),('b',CAST('011' AS BIT))) t(k,v) GROUP BY k ORDER BY k";
        await GroupingAssertions.CheckAsync(
            sql,
            [["a", BitString.Parse("10000"), BitString.Parse("11101"), BitString.Parse("01101")],
             ["b", BitString.Parse("001"), BitString.Parse("011"), BitString.Parse("010")]]);
    }

    /// <summary>Checks filtered rows, null inputs and distinct packed values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiltersAndDistinct()
    {
        const string sql = "SELECT bit_and(v) FILTER (WHERE keep), bit_or(v) FILTER (WHERE keep), "
            + "bit_xor(v) FILTER (WHERE keep), bit_xor(DISTINCT v), bit_or(v) FILTER (WHERE false) FROM "
            + "(VALUES (CAST('10101' AS BIT),true),(CAST('10101' AS BIT),true),"
            + "(CAST('11000' AS BIT),false),(NULL,true)) t(v,keep)";
        await GroupingAssertions.CheckAsync(
            sql,
            [[BitString.Parse("10101"), BitString.Parse("10101"), BitString.Parse("00000"), BitString.Parse("01101"), null]]);
        await GroupingAssertions.CheckAsync("SELECT bit_and(v), bit_or(v), bit_xor(v) FROM (VALUES (CAST(NULL AS BIT))) t(v)", [[null, null, null]]);
    }

    /// <summary>Rejects unequal logical widths within a group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnequalWidths()
    {
        const string sql = "SELECT bit_or(v) FROM (VALUES (CAST('1' AS BIT)),(CAST('01' AS BIT))) t(v)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
