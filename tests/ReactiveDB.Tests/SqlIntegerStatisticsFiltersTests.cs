// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered integer dispersion and paired statistics in SQL.</summary>
public sealed class SqlIntegerStatisticsFiltersTests
{
    /// <summary>Floating-point comparison tolerance.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Combined outer and aggregate-local filters over direct integer columns.</summary>
    private const string Query = "SELECT covar_pop(y,x) FILTER (WHERE g = 1) AS p1, "
        + "covar_pop(y,x) FILTER (WHERE g = 0) AS p0, covar_samp(y,x) FILTER (WHERE g = 0) AS sample, "
        + "regr_slope(y,x) FILTER (WHERE g = 1) AS slope1, regr_slope(y,x) FILTER (WHERE g = 0) AS slope0, "
        + "regr_intercept(y,x) FILTER (WHERE g = 0) AS intercept0, corr(y,x) FILTER (WHERE g = 1) AS correlation, "
        + "regr_count(y,x) FILTER (WHERE g = 1) AS pairs1, regr_count(y,x) FILTER (WHERE g = 0) AS pairs0, "
        + "var_pop(x) FILTER (WHERE g = 1) AS variance1, var_samp(x) FILTER (WHERE g = 0) AS variance0, "
        + "covar_pop(y,x) FILTER (WHERE g = 2) AS absent FROM t WHERE id <= 6";

    /// <summary>Preserves independent masks for the same pair, nulls, and a preceding WHERE clause.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredPairsAndDispersion()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, x INTEGER, y INTEGER, g INTEGER)", token);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,3,1),(2,2,5,1),(3,3,8,0),(4,4,12,0),(5,5,NULL,1),(6,NULL,13,0),(7,10,21,1)",
            token);
        var plan = await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {Query}", SqlVectorizedFixture.Vectorized);
        await Assert.That(plan).IsEqualTo(SqlVectorizedFixture.FilteredLocalAggregate);
        await CheckModeAsync(database, false, VectorExecution.Vector);
        await CheckModeAsync(database, true, VectorExecution.Scalar);
        await CheckModeAsync(database, true, VectorExecution.Vector);
    }

    /// <summary>Checks the same result under one row or batch execution mode.</summary>
    /// <param name="database">Database under test.</param>
    /// <param name="lowered">Whether batch lowering is enabled.</param>
    /// <param name="mode">Batch execution mode.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckModeAsync(Database database, bool lowered, VectorExecution mode)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = mode;
        try
        {
            var row = await database.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
            const double half = 0.5;
            const double two = 2;
            const double four = 4;
            const double variance = 26D / 9D;
            await CheckNearAsync(row["p1"], half);
            await CheckNearAsync(row["p0"], 1);
            await CheckNearAsync(row["sample"], two);
            await CheckNearAsync(row["slope1"], two);
            await CheckNearAsync(row["slope0"], four);
            await CheckNearAsync(row["intercept0"], -four);
            await CheckNearAsync(row["correlation"], 1);
            await Assert.That(row["pairs1"]).IsEqualTo((uint)two);
            await Assert.That(row["pairs0"]).IsEqualTo((uint)two);
            await CheckNearAsync(row["variance1"], variance);
            await CheckNearAsync(row["variance0"], half);
            await Assert.That(row["absent"]).IsNull();
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Checks a non-null DOUBLE value against an absolute tolerance.</summary>
    /// <param name="actual">Actual result.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckNearAsync(object? actual, double expected)
    {
        await Assert.That(actual).IsNotNull();
        await Assert.That(Math.Abs((double)actual! - expected)).IsLessThan(Tolerance);
    }
}
