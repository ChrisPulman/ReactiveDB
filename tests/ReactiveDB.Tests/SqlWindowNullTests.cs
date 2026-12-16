// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies window null treatment and interaction with exclusions.</summary>
public sealed class SqlWindowNullTests
{
    /// <summary>Offsets skip nulls in each direction and stop at the partition edge.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task OffsetsCountNonNullPositions()
    {
        const string sql = "SELECT id, LAG(v IGNORE NULLS) OVER w AS prior, LEAD(v, 2, -1 IGNORE NULLS) OVER w AS next_two,"
            + " LAG(v, 0 IGNORE NULLS) OVER w AS same, LEAD(v RESPECT NULLS) OVER w AS adjacent"
            + " FROM (VALUES (1, 1, NULL), (2, 1, 2), (3, 1, NULL), (4, 1, 4), (5, 2, 5)) t(id, g, v)"
            + " WINDOW w AS (PARTITION BY g ORDER BY id) ORDER BY id";
        int?[] previous = [null, null, 2, 2, null];
        int[] next = [4, -1, -1, -1, -1];
        int?[] current = [null, 2, null, 4, 5];
        int?[] adjacent = [2, null, 4, null, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(current.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["prior"]).IsEqualTo(previous[index]);
            await Assert.That(rows[index]["next_two"]).IsEqualTo(next[index]);
            await Assert.That(rows[index]["same"]).IsEqualTo(current[index]);
            await Assert.That(rows[index]["adjacent"]).IsEqualTo(adjacent[index]);
        }
    }

    /// <summary>Checks retained ties, null peers and all-null frames.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task OrdinalsApplyAfterExclusions()
    {
        const string sql = "SELECT id, FIRST_VALUE(v IGNORE NULLS) OVER w AS head,"
            + " LAST_VALUE(v IGNORE NULLS) OVER w AS tail, NTH_VALUE(v, 2 IGNORE NULLS) OVER w AS second_value,"
            + " FIRST_VALUE(v IGNORE NULLS) OVER (ORDER BY id) AS running"
            + " FROM (VALUES (1, 1, NULL), (2, 1, 2), (3, 2, 3), (4, 2, NULL), (5, 3, NULL)) t(id, k, v)"
            + " WINDOW w AS (ORDER BY k RANGE BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE TIES) ORDER BY id";
        int?[] first = [null, 2, 2, 2, 2];
        int?[] last = [null, 2, 3, 2, 3];
        int?[] second = [null, null, 3, null, 3];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(first.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["head"]).IsEqualTo(first[index]);
            await Assert.That(rows[index]["tail"]).IsEqualTo(last[index]);
            await Assert.That(rows[index]["second_value"]).IsEqualTo(second[index]);
            await Assert.That(rows[index]["running"]).IsEqualTo(first[index]);
        }
    }

    /// <summary>Checks invalid arities and unsupported null modifiers.</summary>
    /// <param name="function">Invalid call.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("NTILE(2 IGNORE NULLS)")]
    [Arguments("LAG(i, 1, 2, 3 IGNORE NULLS)")]
    [Arguments("FIRST_VALUE(i, 1 IGNORE NULLS)")]
    [Arguments("LAST_VALUE(i, 1 IGNORE NULLS)")]
    [Arguments("NTH_VALUE(i IGNORE NULLS)")]
    public async Task InvalidModifierThrows(string function)
    {
        var sql = $"SELECT {function} OVER () AS result FROM range(2) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
