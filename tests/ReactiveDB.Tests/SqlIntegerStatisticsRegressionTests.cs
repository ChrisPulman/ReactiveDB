// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized paired integer regression aggregates.</summary>
public sealed class SqlIntegerStatisticsRegressionTests
{
    /// <summary>Maximum floating-point result error.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Multiple paired reductions share the same input pairs and finalize in y, x order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PairedStatisticsExcludeIncompleteRows()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,3),(2,5),(3,7),(NULL,100),(100,NULL),(NULL,NULL)",
            CancellationToken.None);
        const string sql = "SELECT REGR_COUNT(y,x) AS n, REGR_AVGX(y,x) AS avgx, REGR_AVGY(y,x) AS avgy, "
            + "REGR_SXX(y,x) AS sxx, REGR_SYY(y,x) AS syy, REGR_SXY(y,x) AS sxy, "
            + "COVAR_POP(y,x) AS pop, COVAR_SAMP(y,x) AS sample, CORR(y,x) AS correlation, "
            + "REGR_SLOPE(y,x) AS slope, REGR_INTERCEPT(y,x) AS intercept, REGR_R2(y,x) AS r2, "
            + "REGR_SLOPE(x,y) AS swapped FROM t";
        var plan = await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized);
        await Assert.That(plan).IsEqualTo(SqlVectorizedFixture.Aggregate);
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const uint pairs = 3;
        const double two = 2;
        const double four = 4;
        const double five = 5;
        const double eight = 8;
        await Assert.That(row["n"]).IsEqualTo(pairs);
        await AssertNearAsync(row, "avgx", two);
        await AssertNearAsync(row, "avgy", five);
        await AssertNearAsync(row, "sxx", two);
        await AssertNearAsync(row, "syy", eight);
        await AssertNearAsync(row, "sxy", four);
        await AssertNearAsync(row, "pop", four / pairs);
        await AssertNearAsync(row, "sample", two);
        await AssertNearAsync(row, "correlation", 1);
        await AssertNearAsync(row, "slope", two);
        await AssertNearAsync(row, "intercept", 1);
        await AssertNearAsync(row, "r2", 1);
        await AssertNearAsync(row, "swapped", 1 / two);
    }

    /// <summary>Checks a projected double against an independently calculated value.</summary>
    /// <param name="row">Aggregate output row.</param>
    /// <param name="name">Projected column name.</param>
    /// <param name="expected">Expected statistic.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    private static async Task AssertNearAsync(IReadOnlyDictionary<string, object?> row, string name, double expected)
    {
        var actual = await Assert.That(row[name]).IsTypeOf<double>();
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(Tolerance);
    }
}
