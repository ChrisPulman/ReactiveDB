// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks NTILE with an ordering on its argument.</summary>
public sealed class OrderedRankTileTests
{
    /// <summary>Rows whose argument order differs from the window order.</summary>
    private const string Input = " FROM (VALUES (1, 50, 1), (2, 10, 2), (3, 40, 3), (4, 20, 8), (5, 30, 2)) t(id, v, n) ORDER BY id";

    /// <summary>Full partition frame ordered independently from the NTILE argument.</summary>
    private const string Frame = " OVER (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)";

    /// <summary>Constant bucket counts use the argument ordering, including sparse buckets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstantCountsUseArgumentOrder()
    {
        const string sql = $"SELECT NTILE(2 ORDER BY v){Frame} AS bucket, NTILE(8 ORDER BY v){Frame} AS sparse{Input}";
        long[] expectedBuckets = [2, 1, 2, 1, 1];
        long[] expectedSparse = [5, 1, 4, 2, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedBuckets.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["bucket"]).IsEqualTo(expectedBuckets[index]);
            await Assert.That(rows[index]["sparse"]).IsEqualTo(expectedSparse[index]);
        }
    }

    /// <summary>Each row supplies its bucket count while position follows the argument ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VaryingCountsUseCurrentRowAndArgumentOrder()
    {
        const string sql = $"SELECT NTILE(n ORDER BY v){Frame} AS bucket{Input}";
        long[] expectedBuckets = [1, 1, 2, 2, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedBuckets.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["bucket"]).IsEqualTo(expectedBuckets[index]);
        }
    }
}
