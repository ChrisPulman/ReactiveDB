// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks paired covariance and regression reductions.</summary>
public sealed class PairedStatsTests
{
    /// <summary>Floating-point comparison tolerance.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Two as a double.</summary>
    private const double Two = 2.0;

    /// <summary>Four as a double.</summary>
    private const double Four = 4.0;

    /// <summary>Five as a double.</summary>
    private const double Five = 5.0;

    /// <summary>Eight as a double.</summary>
    private const double Eight = 8.0;

    /// <summary>Three pairs.</summary>
    private const uint ThreePairs = 3U;

    /// <summary>Two pairs.</summary>
    private const uint TwoPairs = 2U;

    /// <summary>Number of pairs result name.</summary>
    private const string Count = "n";

    /// <summary>Population covariance result name.</summary>
    private const string Population = "pop";

    /// <summary>Sample covariance result name.</summary>
    private const string Sample = "sample";

    /// <summary>Correlation result name.</summary>
    private const string Correlation = "correlation";

    /// <summary>Regression slope result name.</summary>
    private const string Slope = "slope";

    /// <summary>Regression intercept result name.</summary>
    private const string Intercept = "intercept";

    /// <summary>Coefficient of determination result name.</summary>
    private const string R2 = "r2";

    /// <summary>Checks all outputs and the y, x argument order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegressionAndCovariance()
    {
        const string sql = "SELECT regr_count(y,x) AS n, regr_avgx(y,x) AS avgx, regr_avgy(y,x) AS avgy, "
            + "regr_sxx(y,x) AS sxx, regr_sxy(y,x) AS sxy, regr_syy(y,x) AS syy, "
            + "covar_pop(y,x) AS pop, covar_samp(y,x) AS sample, corr(y,x) AS correlation, "
            + "regr_slope(y,x) AS slope, regr_intercept(y,x) AS intercept, regr_r2(y,x) AS r2, regr_slope(x,y) AS swapped "
            + "FROM (VALUES (1,3), (2,5), (3,7), (NULL,9), (9,NULL)) t(x,y)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Count]).IsTypeOf<uint>();
        await Assert.That(row[Count]).IsEqualTo(ThreePairs);
        foreach (var entry in row)
        {
            if (entry.Key != Count)
            {
                await Assert.That(entry.Value).IsTypeOf<double>();
            }
        }

        await Assert.That(row["avgx"]).IsEqualTo(Two);
        await Assert.That(row["avgy"]).IsEqualTo(Five);
        await Assert.That(row["sxx"]).IsEqualTo(Two);
        await Assert.That(row["sxy"]).IsEqualTo(Four);
        await Assert.That(row["syy"]).IsEqualTo(Eight);
        const double population = 1.3333333333333333;
        await Assert.That(Math.Abs((double)row[Population]! - population) < Tolerance).IsTrue();
        await Assert.That(row[Sample]).IsEqualTo(Two);
        await Assert.That(Math.Abs((double)row[Correlation]! - 1.0) < Tolerance).IsTrue();
        await Assert.That(row[Slope]).IsEqualTo(Two);
        await Assert.That(row[Intercept]).IsEqualTo(1.0);
        await Assert.That(Math.Abs((double)row[R2]! - 1.0) < Tolerance).IsTrue();
        await Assert.That(row["swapped"]).IsEqualTo(1 / Two);
    }

    /// <summary>Checks empty and singleton inputs and the effect of null pairs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndSingleton()
    {
        const string projections = "SELECT regr_count(y,x) AS n, covar_pop(y,x) AS pop, covar_samp(y,x) AS sample, "
            + "regr_avgx(y,x) AS avgx, regr_avgy(y,x) AS avgy, regr_sxx(y,x) AS sxx, regr_sxy(y,x) AS sxy, "
            + "regr_syy(y,x) AS syy, corr(y,x) AS correlation, regr_slope(y,x) AS slope, "
            + "regr_intercept(y,x) AS intercept, regr_r2(y,x) AS r2 ";
        var snapshot = new Database().Current;
        var noRows = await snapshot.QuerySql("SELECT regr_count(i,i) AS n, covar_pop(i,i) AS pop FROM range(0) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(noRows[Count]).IsEqualTo(0U);
        await Assert.That(noRows[Population]).IsNull();
        var empty = await snapshot.QuerySql($"{projections}FROM (VALUES (NULL,1), (1,NULL)) t(x,y)", CancellationToken.None).SingleAsync();
        await Assert.That(empty[Count]).IsEqualTo(0U);
        foreach (var entry in empty)
        {
            if (entry.Key != Count)
            {
                await Assert.That(entry.Value).IsNull();
            }
        }

        var one = await snapshot.QuerySql($"{projections}FROM (VALUES (2,5), (NULL,1), (1,NULL)) t(x,y)", CancellationToken.None).SingleAsync();
        await Assert.That(one[Count]).IsEqualTo(1U);
        await Assert.That(one[Population]).IsEqualTo(0.0);
        await Assert.That(one[Sample]).IsNull();
        await Assert.That(one["avgx"]).IsEqualTo(Two);
        await Assert.That(one["avgy"]).IsEqualTo(Five);
        await Assert.That(one["sxx"]).IsEqualTo(0.0);
        await Assert.That(one["sxy"]).IsEqualTo(0.0);
        await Assert.That(one["syy"]).IsEqualTo(0.0);
        await Assert.That(double.IsNaN((double)one[Correlation]!)).IsTrue();
        await Assert.That(double.IsNaN((double)one[Slope]!)).IsTrue();
        await Assert.That(one[Intercept]).IsNull();
        await Assert.That(one[R2]).IsNull();
    }

    /// <summary>Checks undefined constant-x and constant-y cases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstantInputs()
    {
        const string select = "SELECT corr(y,x) AS correlation, regr_slope(y,x) AS slope, regr_intercept(y,x) AS intercept, regr_r2(y,x) AS r2 ";
        var snapshot = new Database().Current;
        var constantX = await snapshot.QuerySql($"{select}FROM (VALUES (2,3), (2,5)) t(x,y)", CancellationToken.None).SingleAsync();
        await Assert.That(double.IsNaN((double)constantX[Correlation]!)).IsTrue();
        await Assert.That(double.IsNaN((double)constantX[Slope]!)).IsTrue();
        await Assert.That(constantX[Intercept]).IsNull();
        await Assert.That(constantX[R2]).IsNull();
        var constantY = await snapshot.QuerySql($"{select}FROM (VALUES (1,5), (2,5)) t(x,y)", CancellationToken.None).SingleAsync();
        await Assert.That(double.IsNaN((double)constantY[Correlation]!)).IsTrue();
        await Assert.That(constantY[Slope]).IsEqualTo(0.0);
        await Assert.That(constantY[Intercept]).IsEqualTo(Five);
        await Assert.That(constantY[R2]).IsEqualTo(1.0);
    }

    /// <summary>Shares pair inputs across projections and group predicates while isolating filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilteredProjection()
    {
        const string sql = "SELECT g, regr_avgx(y,x) AS x_mean, regr_avgy(y,x) AS y_mean, "
            + "regr_avgx(y,x) FILTER (WHERE x > 1) AS upper_mean "
            + "FROM (VALUES ('a',1,3), ('a',3,7), ('b',2,1)) t(g,x,y) GROUP BY g HAVING regr_count(y,x) > 1";
        await GroupingAssertions.CheckAsync(sql, [["a", Two, Five, (double)ThreePairs]]);
    }

    /// <summary>Accepts local ordering by either argument of a distinct pair.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedPairs()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT regr_count(DISTINCT y,x ORDER BY y,x), covar_pop(y,x ORDER BY x) FROM (VALUES (1,2), (3,4)) t(x,y)",
            [[TwoPairs, 1D]]);
        const string invalid = "SELECT corr(DISTINCT y,x ORDER BY z) FROM (VALUES (1,2,3)) t(x,y,z)";
        await Assert.That(static async () => await new Database().Current.QuerySql(invalid, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Filters and deduplicates whole pairs independently in each group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedDistinctAndFilter()
    {
        const string sql = "SELECT g, regr_count(DISTINCT y,x) AS n, regr_count(y,x) FILTER (WHERE x > 1) AS filtered, "
            + "covar_pop(DISTINCT y,x) AS pop FROM (VALUES ('a',1,3), ('a',1,3), ('a',1,5), ('a',2,5), "
            + "('b',1,NULL), ('b',NULL,2)) t(g,x,y) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Count]).IsEqualTo(ThreePairs);
        await Assert.That(rows[0]["filtered"]).IsEqualTo(1U);
        const double distinctCovariance = 0.2222222222222222;
        await Assert.That(Math.Abs((double)rows[0][Population]! - distinctCovariance) < Tolerance).IsTrue();
        await Assert.That(rows[1][Count]).IsEqualTo(0U);
        await Assert.That(rows[1][Population]).IsNull();
    }

    /// <summary>Evaluates paired reductions within sliding and partition windows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT id, regr_count(y,x) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS n, "
            + "covar_samp(y,x) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS sample, "
            + "regr_slope(y,x) OVER (PARTITION BY g) AS slope FROM "
            + "(VALUES (1,'a',1,3), (2,'a',2,7), (3,'a',NULL,9), (4,'b',1,1)) t(id,g,x,y) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Count]).IsEqualTo(1U);
        await Assert.That(rows[0][Sample]).IsNull();
        await Assert.That(rows[1][Count]).IsEqualTo(TwoPairs);
        await Assert.That(rows[1][Sample]).IsEqualTo(Two);
        await Assert.That(rows[2][Count]).IsEqualTo(1U);
        await Assert.That(rows[2][Sample]).IsNull();
        await Assert.That(rows[0][Slope]).IsEqualTo(Four);
        await Assert.That(double.IsNaN((double)rows[3][Slope]!)).IsTrue();
    }

    /// <summary>Retains covariance when both inputs have large offsets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeOffsets()
    {
        const string sql = "SELECT covar_pop(y,x) AS pop, regr_slope(y,x) AS slope FROM "
            + "(VALUES (1000000000000,2000000000000), (1000000000002,2000000000004)) t(x,y)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Population]).IsEqualTo(Two);
        await Assert.That(row[Slope]).IsEqualTo(Two);
    }

    /// <summary>Rejects missing or surplus arguments.</summary>
    /// <param name="expression">Invalid call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("corr()")]
    [Arguments("corr(1)")]
    [Arguments("covar_pop(1,2,3)")]
    [Arguments("regr_count(1)")]
    [Arguments("regr_slope(1,2,3)")]
    public async Task InvalidArity(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
