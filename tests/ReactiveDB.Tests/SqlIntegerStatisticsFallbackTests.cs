// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row-engine fallback for unsupported integer statistics shapes.</summary>
public sealed class SqlIntegerStatisticsFallbackTests
{
    /// <summary>Rendered unit variance result.</summary>
    private const string Unit = "r=Double:1;\n";

    /// <summary>Unsupported grouped, distinct, weighted, wide, floating and conditional inputs remain on the row engine.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <param name="expected">Expected typed result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT var_pop(DISTINCT x) AS r FROM t", "r=Double:1.25;\n")]
    [Arguments("SELECT covar_pop(DISTINCT y,x) AS r FROM t", "r=Double:2.5;\n")]
    [Arguments("SELECT covar_pop(y,b) AS r FROM t WHERE g = 2", "r=Double:2;\n")]
    [Arguments("SELECT covar_pop(y,b + 1) AS r FROM t WHERE g = 2", "r=Double:2;\n")]
    [Arguments("SELECT covar_pop(CASE WHEN g = 2 THEN y ELSE NULL END,x) AS r FROM t", "r=Double:2;\n")]
    [Arguments("SELECT covar_pop(y,CASE WHEN g = 2 THEN x ELSE NULL END) AS r FROM t", "r=Double:2;\n")]
    [Arguments("SELECT var_pop(b) AS r FROM t WHERE g = 2", Unit)]
    [Arguments("SELECT var_pop(d) AS r FROM t WHERE g = 2", Unit)]
    [Arguments("SELECT var_pop(b + 1) AS r FROM t WHERE g = 2", Unit)]
    [Arguments("SELECT weighted_avg(DISTINCT x,w) AS r FROM t WHERE g = 2", "r=Double:3.5;\n")]
    [Arguments("SELECT g, var_pop(b) AS v, covar_pop(y,x) AS c FROM t WHERE g = 2 GROUP BY g", "g=Int32:2;v=Double:1;c=Double:2;\n")]
    [Arguments("SELECT var_pop(x) AS v, var_pop(b) AS b, covar_pop(y,x) AS c FROM t WHERE g = 2", "v=Double:1;b=Double:1;c=Double:2;\n")]
    [Arguments("SELECT var_pop(x) AS v, covar_pop(y,x) AS c, weighted_avg(x,w ORDER BY g) AS w FROM t WHERE g = 2", "v=Double:1;c=Double:2;w=Double:3.5;\n")]
    public async Task IneligibleReductions_RetainRowPlanAndValues(string sql, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x INTEGER, y INTEGER, b BIGINT, d DOUBLE, w INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,3,1,1,1),(1,3,7,3,3,3),(1,1,3,1,1,1),(2,2,5,2,2,1),(2,4,9,4,4,3)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.None);
        await Assert.That(result).IsEqualTo(expected);
    }
}
