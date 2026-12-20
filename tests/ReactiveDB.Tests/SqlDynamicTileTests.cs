// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row-dependent bucket counts in SQL window functions.</summary>
public sealed class SqlDynamicTileTests
{
    /// <summary>Evaluates the bucket count for each row within its ordered partition.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task TileUsesCurrentRowsBucketExpression()
    {
        const string sql = "SELECT g, id, NTILE(n) OVER (PARTITION BY g ORDER BY id) AS bucket,"
            + " NTILE(n + 1) OVER (PARTITION BY g ORDER BY id) AS computed"
            + " FROM (VALUES (1, 1, 1), (1, 2, 2), (1, 3, 3), (1, 4, 8), (1, 5, 2),"
            + " (2, 1, 8), (2, 2, 2), (2, 3, 3)) t(g, id, n) ORDER BY g, id";
        long[] buckets = [1, 1, 2, 4, 2, 1, 1, 3];
        long[] computed = [1, 1, 2, 4, 3, 1, 2, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(buckets.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["bucket"]).IsEqualTo(buckets[index]);
            await Assert.That(rows[index]["computed"]).IsEqualTo(computed[index]);
        }
    }
}
