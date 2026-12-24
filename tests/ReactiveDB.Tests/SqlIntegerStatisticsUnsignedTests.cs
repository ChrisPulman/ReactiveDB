// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact products above the signed 64-bit range and pooled group storage.</summary>
public sealed class SqlIntegerStatisticsUnsignedTests
{
    /// <summary>Projects dispersion, paired totals and a mixed signedness regression.</summary>
    private const string Measures = "VAR_POP(x) AS v,COVAR_POP(y,x) AS c,REGR_SLOPE(y,x) AS r,REGR_SLOPE(z,x) AS m";

    /// <summary>Exercises both global and grouped paths at the unsigned upper bound.</summary>
    /// <param name="grouped">Whether to intern group keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FullRangeAsync(bool grouped)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x UINTEGER, y UINTEGER, z INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,4294967293,4294967291,-1),(1,4294967295,4294967295,-7),(1,NULL,0,NULL)",
            CancellationToken.None);
        var query = grouped ? $"SELECT {Measures} FROM t GROUP BY g" : $"SELECT {Measures} FROM t";
        var path = grouped ? SqlVectorizedFixture.Grouped : SqlVectorizedFixture.Aggregate;
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, path);
        await Assert.That(rows).IsEqualTo("v=Double:1;c=Double:2;r=Double:2;m=Double:-3;\n");
    }

    /// <summary>Grows a rented buffer after a full batch and checks reuse with no qualifying pairs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrowAndReuseAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x UINTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT 0,4294967295 FROM range(2048)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT i,1 FROM range(1,65) t(i)", CancellationToken.None);
        const string query = "SELECT g,REGR_COUNT(x,x) AS n,VAR_POP(x) AS v FROM t GROUP BY g";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Grouped);
        await Assert.That(rows).Contains("g=Int32:0;n=UInt32:2048;v=Double:0;");
        await Assert.That(rows).Contains("g=Int32:64;n=UInt32:1;v=Double:0;");
        const string empty = "SELECT REGR_COUNT(x,x) FILTER (WHERE g < 0) AS n FROM t GROUP BY g HAVING g = 0";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, empty, SqlVectorizedFixture.LocalGrouped);
        await Assert.That(result).IsEqualTo("n=UInt32:0;\n");
    }
}
