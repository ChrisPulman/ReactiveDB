// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks casts inside and after bracket slices without confusing cast tokens with slice separators.</summary>
public sealed class BracketSliceCastTests
{
    /// <summary>Alias of the selected result.</summary>
    private const string ResultName = "value";

    /// <summary>Expected second selected value.</summary>
    private const int Three = 3;

    /// <summary>Explicit CAST and postfix casts bind independently in slice endpoints and steps.</summary>
    /// <param name="bounds">Slice bounds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAST('1' AS INTEGER):CAST('3' AS INTEGER):CAST('2' AS INTEGER)")]
    [Arguments("'1'::INTEGER:'3'::INTEGER:'2'::INTEGER")]
    [Arguments("1:-:'2'::INTEGER")]
    public async Task CastBoundsSelectExpectedElements(string bounds)
    {
        var sql = $"SELECT [1,2,3][{bounds}] AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var list = (IList)row[ResultName]!;
        const int count = 2;
        await Assert.That(list.Count).IsEqualTo(count);
        await Assert.That(list[0]).IsEqualTo(1);
        await Assert.That(list[1]).IsEqualTo(Three);
    }

    /// <summary>A completed slice can be cast before another casted bracket lookup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SliceCastAndIndexCompose()
    {
        const string sql = "SELECT ([1,2,3][1:3:2]::BIGINT[])['2'::INTEGER] AS value,"
            + " CAST([1,2,3][CAST('1' AS INTEGER):CAST('3' AS INTEGER):2] AS BIGINT[])[CAST('1' AS INTEGER)] AS first_value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultName]).IsEqualTo((long)Three);
        await Assert.That(row["first_value"]).IsEqualTo(1L);
    }

    /// <summary>Colon characters inside quoted list values and map keys do not become slice separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedColonsRemainLiteral()
    {
        const string sql = "SELECT ['a:b','c::d','e'][CAST('1' AS INTEGER):'2'::INTEGER][2] AS value,"
            + " MAP(['a:b'],['ok'])['a:b'::VARCHAR] AS mapped";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultName]).IsEqualTo("c::d");
        await Assert.That(row["mapped"]).IsEqualTo("ok");
    }

    /// <summary>Adjacent colons are always postfix casts, including within bracket indexing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleColonIsNeverAnOmittedSliceEndpoint()
    {
        const string sql = "SELECT [1,2,3][1::BIGINT] AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultName]).IsEqualTo(1);
    }
}
