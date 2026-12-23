// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks ranked extrema preserve nested values and exact decimal ordering.</summary>
public sealed class RankedExtremaNestedTests
{
    /// <summary>Number of requested ranked values.</summary>
    private const int Two = 2;

    /// <summary>Expected largest nested child.</summary>
    private const int Three = 3;

    /// <summary>Nested lists are compared lexicographically and retained as whole values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedListsAreSortedWithoutFlattening()
    {
        const string sql = "SELECT MIN(v,2) AS lo, MAX(v,2) AS hi FROM (VALUES ([2,1]),([1,3]),([1,2]),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var minimum = (IList)row["lo"]!;
        var maximum = (IList)row["hi"]!;
        await Assert.That(minimum.Count).IsEqualTo(Two);
        await Assert.That(maximum.Count).IsEqualTo(Two);
        await Assert.That(((IList)minimum[0]!)[0]).IsEqualTo(1);
        await Assert.That(((IList)minimum[0]!)[1]).IsEqualTo(Two);
        await Assert.That(((IList)minimum[1]!)[1]).IsEqualTo(Three);
        await Assert.That(((IList)maximum[0]!)[0]).IsEqualTo(Two);
        await Assert.That(((IList)maximum[1]!)[1]).IsEqualTo(Three);
    }

    /// <summary>Ranked structures retain named fields and sorted list positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructureValuesRemainAddressable()
    {
        const string sql = "SELECT lo[1].x AS first_min, lo[2].x AS second_min, hi[1].x AS first_max, hi[2].x AS second_max"
            + " FROM (SELECT MIN(v,2) AS lo, MAX(v,2) AS hi FROM"
            + " (VALUES (STRUCT_PACK(x := 3)),(STRUCT_PACK(x := 1)),(STRUCT_PACK(x := 2))) t(v)) ranked";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["first_min"]).IsEqualTo(1);
        await Assert.That(row["second_min"]).IsEqualTo(Two);
        await Assert.That(row["first_max"]).IsEqualTo(Three);
        await Assert.That(row["second_max"]).IsEqualTo(Two);
    }

    /// <summary>Postfix fields support quoted and chained names and null intermediate structures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PostfixFieldsSupportQuotedChainedAndNullValues()
    {
        const string sql = "SELECT [STRUCT_PACK(outer_value := {'odd field': 7})][1].outer_value.\"odd field\" AS value,"
            + " [STRUCT_PACK(a := STRUCT_PACK(b := 7))][1].a.b AS chained, "
            + " [CAST(NULL AS STRUCT(x INTEGER))][1].x AS missing_value";
        const int expected = 7;
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(expected);
        await Assert.That(row["chained"]).IsEqualTo(expected);
        await Assert.That(row["missing_value"]).IsNull();
        const string invalid = "SELECT [STRUCT_PACK(x := 1)][1].missing AS value";
        await Assert.That(static async () => await new Database().Current.QuerySql(invalid, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Decimal values beyond binary precision retain exact rank and duplicate membership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactDecimalsRetainAdjacentValuesAndDuplicates()
    {
        const string sql = "SELECT lo[1]::VARCHAR AS first_min, lo[2]::VARCHAR AS second_min,"
            + " hi[1]::VARCHAR AS first_max, hi[2]::VARCHAR AS second_max FROM"
            + " (SELECT MIN(v,2) AS lo, MAX(v,2) AS hi FROM"
            + " (VALUES ('9007199254740992.01'::DECIMAL(20,2)),('9007199254740992.02'::DECIMAL(20,2)),"
            + " ('9007199254740992.02'::DECIMAL(20,2)),(NULL)) t(v)) ranked";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const string lower = "9007199254740992.01";
        const string higher = "9007199254740992.02";
        await Assert.That(row["first_min"]).IsEqualTo(lower);
        await Assert.That(row["second_min"]).IsEqualTo(higher);
        await Assert.That(row["first_max"]).IsEqualTo(higher);
        await Assert.That(row["second_max"]).IsEqualTo(higher);
    }
}
