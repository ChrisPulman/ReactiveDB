// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks shared grouped statistics across selections and scan boundaries.</summary>
public sealed class SqlIntegerStatisticsGroupedTests
{
    /// <summary>Checks sparse group keys, mixed aggregates and independent pair masks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedPairsAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, s VARCHAR, x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (-9,'a',1,3), (0,'b',0,4), (-9,'a',3,7), (-9,'b',NULL,4), (-9,'b',1,NULL), (NULL,'b',2,9)",
            CancellationToken.None);
        const string query = "SELECT g,s,COUNT(*) AS n,VAR_POP(x) AS v,REGR_COUNT(y,x) FILTER (WHERE y > 1) AS p, "
            + "REGR_SLOPE(y,x) FILTER (WHERE y > 1) AS r FROM t WHERE x > 0 OR x IS NULL GROUP BY g,s";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.FilteredLocalGrouped);
        await Assert.That(rows).Contains("n=Int64:2;v=Double:1;p=UInt32:2;r=Double:2;");
        await Assert.That(rows).Contains("n=Int64:2;v=Double:0;p=UInt32:0;");
        await Assert.That(rows).Contains("n=Int64:1;v=Double:0;p=UInt32:1;");
    }

    /// <summary>Checks cancellation of large offsets and group-local HAVING projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeOffsetsAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,2147483645,-2147483648),(2,1,2),(1,2147483647,-2147483644),(2,1,5)",
            CancellationToken.None);
        const string query = "SELECT g,VAR_POP(x) AS v,REGR_SLOPE(y,x) AS r,REGR_SXX(y,x) AS xx FROM t GROUP BY g HAVING VAR_POP(x) > 0";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Grouped);
        await Assert.That(rows).IsEqualTo("g=Int32:1;v=Double:1;r=Double:2;xx=Double:2;\n");
    }

    /// <summary>Preserves earlier totals as later batches introduce additional keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtendGroupsAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT 99, 2, 5 FROM range(2048)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,1,3),(1,3,7),(99,2,5)", CancellationToken.None);
        const string query = "SELECT g,VAR_POP(x) AS v,REGR_COUNT(y,x) AS p,COVAR_POP(y,x) AS c FROM t GROUP BY g";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Grouped);
        await Assert.That(rows).IsEqualTo("g=Int32:99;v=Double:0;p=UInt32:2049;c=Double:0;\ng=Int32:1;v=Double:1;p=UInt32:2;c=Double:2;\n");
    }
}
