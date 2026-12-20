// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies argument ordering for window value functions.</summary>
public sealed class SqlSecondaryOrderTests
{
    /// <summary>Orders each rolling frame independently and resets at partition boundaries.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ValueFunctions_OrderWithinRollingPartition()
    {
        const string sql = "SELECT id, FIRST_VALUE(v ORDER BY k DESC) OVER w AS head,"
            + " LAST_VALUE(v ORDER BY k, id) OVER w AS tail"
            + " FROM (VALUES (1, 'a', 2, 10), (2, 'a', 3, NULL), (3, 'a', 3, 30),"
            + " (4, 'a', 1, 40), (5, 'b', 9, 50), (6, 'b', 2, 60)) t(id, g, k, v)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) ORDER BY id";
        int?[] first = [10, null, null, null, 50, 50];
        int?[] last = [10, null, 30, 30, 50, 50];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(first.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["head"]).IsEqualTo(first[index]);
            await Assert.That(rows[index]["tail"]).IsEqualTo(last[index]);
        }
    }

    /// <summary>Preserves frame order for equal argument keys, including null values.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ValueFunctions_EqualArgumentKeysPreserveFrameOrder()
    {
        const string sql = "SELECT id, FIRST_VALUE(v ORDER BY k) OVER w AS head,"
            + " LAST_VALUE(v ORDER BY k) OVER w AS tail"
            + " FROM (VALUES (1, 1, 10), (2, 1, NULL), (3, 1, 30), (4, 1, 40)) t(id, k, v)"
            + " WINDOW w AS (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) ORDER BY id";
        int?[] first = [10, 10, null, 30];
        int?[] last = [10, null, 30, 40];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(first.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["head"]).IsEqualTo(first[index]);
            await Assert.That(rows[index]["tail"]).IsEqualTo(last[index]);
        }
    }
}
