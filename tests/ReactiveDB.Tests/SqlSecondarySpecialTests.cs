// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks hidden computed secondary keys containing IEEE special values.</summary>
public sealed class SqlSecondarySpecialTests
{
    /// <summary>Full sorting plan.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Bounded sorting plan.</summary>
    private const string TopPlan = "scan, top n, projection";

    /// <summary>Rows in the special-value fixture.</summary>
    private const int RowCount = 18;

    /// <summary>Rows retained by bounded sorting.</summary>
    private const int Limit = 11;

    /// <summary>Checks row parity with ascending and descending computed secondary keys.</summary>
    /// <param name="descending">Whether to reverse the secondary key.</param>
    /// <param name="bounded">Whether to use top n.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task HiddenDivisionKeys(bool descending, bool bounded)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, numerator DOUBLE, denominator DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,0,0e0,0e0), (2,0,1e0,0e0), (3,0,-1e0,0e0),"
            + " (4,0,0e0,1e0), (5,0,CAST('-0' AS DOUBLE),1e0), (6,0,2e0,1e0),"
            + " (7,0,0e0,0e0), (8,0,0e0,1e0), (9,0,CAST('-0' AS DOUBLE),1e0),"
            + " (10,1,0e0,0e0), (11,1,1e0,0e0), (12,1,-1e0,0e0),"
            + " (13,1,0e0,1e0), (14,1,CAST('-0' AS DOUBLE),1e0), (15,1,-2e0,1e0),"
            + " (16,1,0e0,0e0), (17,1,0e0,1e0), (18,1,CAST('-0' AS DOUBLE),1e0)", CancellationToken.None);
        var direction = descending ? " DESC" : string.Empty;
        var pagination = bounded ? $" LIMIT {Limit}" : string.Empty;
        var sql = $"SELECT id FROM t ORDER BY k, numerator / denominator{direction}, id{pagination}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, bounded ? TopPlan : SortPlan);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(bounded ? Limit : RowCount);
    }
}
