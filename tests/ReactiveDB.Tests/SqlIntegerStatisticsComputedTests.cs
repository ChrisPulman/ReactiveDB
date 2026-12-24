// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed integer statistics against the row engine and independent results.</summary>
public sealed class SqlIntegerStatisticsComputedTests
{
    /// <summary>Computed statistics after a WHERE predicate.</summary>
    private const string Selected = "scan, filter, computed input, aggregate";

    /// <summary>Computed statistics with aggregate-local predicates.</summary>
    private const string Masked = "scan, aggregate filter, computed input, aggregate";

    /// <summary>Checks eligible translations of either coordinate or both.</summary>
    /// <param name="expression">Aggregate with computed inputs.</param>
    /// <param name="expected">Expected double in the rendered result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("VAR_POP(x + 1)", "1")]
    [Arguments("COVAR_POP(y,x + 1)", "2")]
    [Arguments("COVAR_POP(y - 1,x)", "2")]
    [Arguments("REGR_SLOPE(y * 3,x + 1)", "6")]
    [Arguments("REGR_INTERCEPT(y - 1,x + 1)", "-2")]
    public async Task CoordinateExpressionsAsync(string expression, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT {expression} AS r FROM t WHERE g = 2";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Selected);
        await Assert.That(rows).IsEqualTo($"r=Double:{expected};\n");
    }

    /// <summary>Checks overflow in a predictor even when its response is null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedOverflowAsync()
    {
        var db = await CreateAsync();
        const string query = "SELECT REGR_COUNT(y,x + 1) FILTER (WHERE g = 1) AS n FROM t";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, Masked);
        await Assert.That(rows).IsEqualTo("!OverflowException");
    }

    /// <summary>Shared masked arguments remain isolated from other filters and rejected rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentSelectionsAsync()
    {
        var db = await CreateAsync();
        const string query = "SELECT g,VAR_POP(x + 1) FILTER (WHERE g = 2) AS v, "
            + "REGR_COUNT(y - 1,x + 1) FILTER (WHERE g = 2) AS n, REGR_SLOPE(y - 1,x + 1) FILTER (WHERE g = 2) AS r, "
            + "REGR_COUNT(y - 1,x + 1) FILTER (WHERE g = 3) AS p FROM t WHERE g > 0 GROUP BY g";
        const string plan = "scan, filter, aggregate filter, computed input, grouped aggregate";
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, plan);
        await Assert.That(rows).IsEqualTo(
            "g=Int32:1;v=:;n=UInt32:0;r=:;p=UInt32:0;\ng=Int32:2;v=Double:1;n=UInt32:2;r=Double:2;p=UInt32:0;\ng=Int32:3;v=:;n=UInt32:0;r=:;p=UInt32:1;\n");
    }

    /// <summary>Creates a rejected overflowing coordinate, valid pairs and a partial pair.</summary>
    /// <returns>Test database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,2147483647,NULL),(2,2,5),(2,4,9),(2,NULL,NULL),(3,1,3)", CancellationToken.None);
        return db;
    }
}
