// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies secondary ordering combined with null treatment.</summary>
public sealed class SqlSecondaryNullTests
{
    /// <summary>Orders retained non-null values before selecting their ordinals.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task MixedNullsUseSecondaryOrder()
    {
        const int expectedCount = 4;
        const int expectedFirst = 20;
        const int expectedLast = 40;
        const string sql = "SELECT FIRST_VALUE(v ORDER BY k IGNORE NULLS) OVER w AS head,"
            + " LAST_VALUE(v ORDER BY k IGNORE NULLS) OVER w AS tail,"
            + " NTH_VALUE(v, 2 ORDER BY k IGNORE NULLS) OVER w AS second_value,"
            + " NTH_VALUE(v, 3 ORDER BY k IGNORE NULLS) OVER w AS missing"
            + " FROM (VALUES (1, 4, 40), (2, 1, NULL), (3, 2, 20), (4, 3, NULL)) t(id,k,v)"
            + " WINDOW w AS (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row["head"]).IsEqualTo(expectedFirst);
            await Assert.That(row["tail"]).IsEqualTo(expectedLast);
            await Assert.That(row["second_value"]).IsEqualTo(expectedLast);
            await Assert.That(row["missing"]).IsNull();
        }
    }

    /// <summary>Returns null for each ordinal when every value is null.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task AllNullValuesHaveNoOrdinal()
    {
        const int expectedCount = 2;
        const string sql = "SELECT FIRST_VALUE(v ORDER BY k IGNORE NULLS) OVER () AS head,"
            + " LAST_VALUE(v ORDER BY k IGNORE NULLS) OVER () AS tail,"
            + " NTH_VALUE(v, 1 ORDER BY k IGNORE NULLS) OVER () AS ordinal"
            + " FROM (VALUES (2, NULL), (1, NULL)) t(k,v)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row["head"]).IsNull();
            await Assert.That(row["tail"]).IsNull();
            await Assert.That(row["ordinal"]).IsNull();
        }
    }

    /// <summary>Excludes peers before ordering and skipping nulls, retaining the current row.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ExcludeTiesRetainsCurrentNullAndNonNullRows()
    {
        const string sql = "SELECT id, FIRST_VALUE(v ORDER BY k IGNORE NULLS) OVER w AS head,"
            + " LAST_VALUE(v ORDER BY k IGNORE NULLS) OVER w AS tail,"
            + " NTH_VALUE(v, 2 ORDER BY k IGNORE NULLS) OVER w AS second_value"
            + " FROM (VALUES (1, 1, 4, NULL), (2, 1, 3, 30), (3, 2, 2, 20), (4, 2, 1, NULL)) t(id,g,k,v)"
            + " WINDOW w AS (ORDER BY g RANGE BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW EXCLUDE TIES) ORDER BY id";
        int?[] first = [null, 30, 20, 30];
        int?[] last = [null, 30, 30, 30];
        int?[] second = [null, null, 30, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(first.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["head"]).IsEqualTo(first[index]);
            await Assert.That(rows[index]["tail"]).IsEqualTo(last[index]);
            await Assert.That(rows[index]["second_value"]).IsEqualTo(second[index]);
        }
    }
}
