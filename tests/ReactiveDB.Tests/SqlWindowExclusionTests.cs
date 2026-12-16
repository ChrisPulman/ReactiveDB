// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests window frame exclusions.</summary>
public sealed class SqlWindowExclusionTests
{
    /// <summary>Checks excluded rows and peers for all frame units.</summary>
    /// <param name="unit">Frame unit.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ROWS")]
    [Arguments("RANGE")]
    [Arguments("GROUPS")]
    public async Task ExclusionModesApplyToEachFrameUnit(string unit)
    {
        var common = $" OVER (ORDER BY k {unit} BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE ";
        var sql = $"SELECT id, SUM(id){common}CURRENT ROW) AS without_current,"
            + $" SUM(id){common}GROUP) AS without_group,"
            + $" SUM(id){common}TIES) AS without_ties,"
            + $" SUM(id){common}NO OTHERS) AS all_values,"
            + $" COUNT(*){common}GROUP) AS other_count"
            + " FROM (VALUES (1, 1), (2, 1), (3, 2), (4, 2), (5, 3)) t(id, k) ORDER BY id";
        decimal[] current = [14, 13, 12, 11, 10];
        decimal[] group = [12, 12, 8, 8, 10];
        decimal[] ties = [13, 14, 11, 12, 15];
        decimal[] all = [15, 15, 15, 15, 15];
        long[] counts = [3, 3, 3, 3, 4];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(current.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["without_current"]).IsEqualTo(current[index]);
            await Assert.That(rows[index]["without_group"]).IsEqualTo(group[index]);
            await Assert.That(rows[index]["without_ties"]).IsEqualTo(ties[index]);
            await Assert.That(rows[index]["all_values"]).IsEqualTo(all[index]);
            await Assert.That(rows[index]["other_count"]).IsEqualTo(counts[index]);
        }
    }

    /// <summary>Value functions count only the rows remaining after exclusion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ValueFunctionsSkipExcludedPeers()
    {
        const string frame = " OVER (ORDER BY k ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE GROUP)";
        const string sql = "SELECT id, FIRST_VALUE(id)" + frame + " AS first_value, LAST_VALUE(id)" + frame + " AS last_value,"
            + " NTH_VALUE(id, 2)" + frame + " AS second_value"
            + " FROM (VALUES (1, 1), (2, 1), (3, 2), (4, 2), (5, 3)) t(id, k) ORDER BY id";
        int[] first = [3, 3, 1, 1, 1];
        int[] last = [5, 5, 5, 5, 4];
        int[] second = [4, 4, 2, 2, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(first.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["first_value"]).IsEqualTo(first[index]);
            await Assert.That(rows[index]["last_value"]).IsEqualTo(last[index]);
            await Assert.That(rows[index]["second_value"]).IsEqualTo(second[index]);
        }
    }

    /// <summary>Empty frames yield null values and zero counts after exclusion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExclusionCanEmptyFrame()
    {
        const string frame = " OVER (ORDER BY i ROWS BETWEEN CURRENT ROW AND CURRENT ROW EXCLUDE CURRENT ROW)";
        const string sql = "SELECT i, COUNT(*)" + frame + " AS n, SUM(i)" + frame + " AS total,"
            + " FIRST_VALUE(i)" + frame + " AS first_value, LAST_VALUE(i)" + frame + " AS last_value,"
            + " NTH_VALUE(i, 1)" + frame + " AS one_value FROM range(2) t(i) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        foreach (var row in rows)
        {
            await Assert.That(row["n"]).IsEqualTo(0L);
            await Assert.That(row["total"]).IsNull();
            await Assert.That(row["first_value"]).IsNull();
            await Assert.That(row["last_value"]).IsNull();
            await Assert.That(row["one_value"]).IsNull();
        }
    }

    /// <summary>Checks exclusion when a peer group extends past a physical frame edge.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExclusionRespectsFrameEdges()
    {
        const string frame = " OVER (ORDER BY k ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE TIES)";
        const string sql = $"SELECT id, SUM(id){frame} AS total, COUNT(*){frame} AS n FROM (VALUES (1, 1), (2, 1), (3, 1), (4, 2)) t(id, k) ORDER BY id";
        decimal[] totals = [1, 2, 7, 7];
        long[] counts = [1, 1, 2, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(totals.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["total"]).IsEqualTo(totals[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(counts[index]);
        }
    }

    /// <summary>Tests exclusions on non-invertible reductions and the retained current row.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task DistinctAndOffsetProjectionsUseVisiblePositions()
    {
        const string sql = "SELECT i, COUNT(DISTINCT v) OVER w AS uniques, FIRST_VALUE(i) OVER w AS head,"
            + " LAST_VALUE(i) OVER w AS tail, SUM(v) FILTER (WHERE i <> 2) OVER w AS amount,"
            + " LAG(i) OVER w AS prior, NTH_VALUE(i, 2) OVER w AS second_row"
            + " FROM (VALUES (1, 2), (2, 2), (3, 4), (4, 4)) t(i, v)"
            + " WINDOW w AS (ORDER BY v ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING EXCLUDE TIES) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        int[] heads = [1, 2, 1, 1];
        int[] tails = [4, 4, 3, 4];
        int[] seconds = [3, 3, 2, 2];
        decimal[] amounts = [10, 8, 6, 6];
        const long uniques = 2;
        await Assert.That(rows.Length).IsEqualTo(heads.Length);
        for (var index = 0; index < heads.Length; index++)
        {
            await Assert.That(rows[index]["uniques"]).IsEqualTo(uniques);
            await Assert.That(rows[index]["head"]).IsEqualTo(heads[index]);
            await Assert.That(rows[index]["tail"]).IsEqualTo(tails[index]);
            await Assert.That(rows[index]["second_row"]).IsEqualTo(seconds[index]);
            await Assert.That(rows[index]["amount"]).IsEqualTo(amounts[index]);
        }

        await Assert.That(rows[1]["prior"]).IsEqualTo(1);
    }

    /// <summary>Rejects malformed exclusion clauses.</summary>
    /// <param name="exclusion">Invalid exclusion syntax.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("EXCLUDE")]
    [Arguments("EXCLUDE ROW")]
    [Arguments("EXCLUDE CURRENT")]
    [Arguments("EXCLUDE OTHER")]
    [Arguments("EXCLUDE GROUP TIES")]
    public async Task InvalidExclusionThrows(string exclusion)
    {
        var sql = $"SELECT SUM(i) OVER (ORDER BY i ROWS 1 PRECEDING {exclusion}) AS total FROM range(2) t(i)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
