// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests row-dependent ordinals for SQL NTH_VALUE.</summary>
public sealed class SqlDynamicNthTests
{
    /// <summary>Window output label.</summary>
    private const string Result = "result";

    /// <summary>Each row supplies its own ordinal, and null values still occupy positions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DynamicOrdinalRespectsNulls()
    {
        const string sql = "SELECT id, NTH_VALUE(v, n) OVER w AS implicit_nulls,"
            + " NTH_VALUE(v, n RESPECT NULLS) OVER w AS explicit_nulls"
            + " FROM (VALUES (1, NULL, 1), (2, 20, 2), (3, 30, 3), (4, 40, 5)) t(id, v, n)"
            + " WINDOW w AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING) ORDER BY id";
        int?[] expected = [null, 20, 30, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["implicit_nulls"]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["explicit_nulls"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Expressions use the current row, including when the frame changes per row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrdinalExpressionUsesCurrentRowAndFrame()
    {
        const string sql = "SELECT id, NTH_VALUE(v, n + 1) OVER (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS result"
            + " FROM (VALUES (1, 10, 0), (2, 20, 1), (3, 30, 0), (4, 40, 4)) t(id, v, n) ORDER BY id";
        int?[] expected = [10, 20, 10, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][Result]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Dynamic ordinals count positions remaining after peer exclusion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DynamicOrdinalCountsRowsAfterExclusion()
    {
        const string sql = "SELECT id, NTH_VALUE(id, n RESPECT NULLS) OVER (ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING"
            + " AND UNBOUNDED FOLLOWING EXCLUDE GROUP) AS result"
            + " FROM (VALUES (1, 1, 1), (2, 1, 2), (3, 2, 1), (4, 2, 3), (5, 3, 5)) t(id, k, n) ORDER BY id";
        int?[] expected = [3, 4, 1, 5, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][Result]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>A maximum integer ordinal remains out of range even for a shifted frame.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MaximumOrdinalDoesNotOverflowFramePosition()
    {
        const string sql = "SELECT id, NTH_VALUE(id, n) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS result"
            + " FROM (VALUES (1, 1), (2, 2147483647), (3, 2147483647)) t(id, n) ORDER BY id";
        int?[] expected = [1, null, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][Result]).IsEqualTo(expected[index]);
        }
    }
}
