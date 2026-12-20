// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bit position list reductions.</summary>
public sealed class ListBitStringTests
{
    /// <summary>Uses inferred and explicit ranges and ignores null observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Ranges()
    {
        const string sql = "SELECT list_aggregate([1,NULL,3,3], 'bitstring_agg'), "
            + "list_aggregate([1,3], 'bitstring_agg', 0, 4), list_bitstring_agg([1,3]), "
            + "list_bitstring_agg([1,3],0,4), list_bitstring_agg(NULL), list_bitstring_agg([]), list_bitstring_agg([NULL])";
        await GroupingAssertions.CheckAsync(sql, [[BitString.Parse("101"), BitString.Parse("01010"), BitString.Parse("101"), BitString.Parse("01010"), null, null, null]]);
    }

    /// <summary>Rejects incomplete bounds and out of range positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var snapshot = new Database().Current;
        foreach (var sql in new[]
        {
            "SELECT list_bitstring_agg()",
            "SELECT list_bitstring_agg([1],0)",
            "SELECT list_aggregate([1], 'bitstring_agg', 0)",
            "SELECT list_aggregate([1], 'bitstring_agg', NULL, 2)",
            "SELECT list_aggregate([1], 'bitstring_agg', 2, 0)",
            "SELECT list_aggregate([3], 'bitstring_agg', 0, 2)",
        })
        {
            await Assert.That(async () => await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
