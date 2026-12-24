// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks INTEGER statistical reduction edge cases and their public reader carriers.</summary>
public sealed class SqlIntegerStatisticsEmptyTests
{
    /// <summary>Source query with independent dispersion and pairwise regression inputs.</summary>
    private const string Query = "SELECT var_pop(x) AS vp,var_samp(x) AS vs,stddev_pop(x) AS dp,stddev_samp(x) AS ds,"
        + "regr_count(y,x) AS n,covar_pop(y,x) AS cp,covar_samp(y,x) AS cs,corr(y,x) AS c,"
        + "regr_slope(y,x) AS slope,regr_intercept(y,x) AS intercept,regr_r2(y,x) AS r2 FROM t";

    /// <summary>Non-null singleton predictor.</summary>
    private const double Two = 2;

    /// <summary>Number of complete pairs in each constant fixture.</summary>
    private const uint PairCount = 2;

    /// <summary>Constant response mean.</summary>
    private const double Seven = 7;

    /// <summary>Empty and all-null inputs produce a zero unsigned pair count and null statistics.</summary>
    /// <param name="allNull">Whether to insert all-null rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyAndAllNull(bool allNull) => CheckAsync(
        allNull ? "INSERT INTO t VALUES(NULL,NULL),(NULL,NULL)" : string.Empty,
        [null, null, null, null, 0U, null, null, null, null, null, null]);

    /// <summary>One complete pair retains population zeros but has insufficient sample degrees of freedom.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OneRemainingPair() => CheckAsync(
        "INSERT INTO t VALUES(NULL,1),(2,3),(NULL,NULL)",
        [0D, null, 0D, null, 1U, 0D, null, double.NaN, double.NaN, null, null]);

    /// <summary>Constant predictors retain NaN slope and correlation with null intercept and determination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConstantPredictor() => CheckAsync(
        "INSERT INTO t VALUES(2,3),(2,5)",
        [0D, 0D, 0D, 0D, PairCount, 0D, 0D, double.NaN, double.NaN, null, null]);

    /// <summary>A constant response with varying predictors has zero slope and unit determination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConstantResponse() => CheckAsync(
        "INSERT INTO t VALUES(1,7),(3,7)",
        [1D, Two, 1D, Math.Sqrt(Two), PairCount, 0D, 0D, double.NaN, 0D, Seven, 1D]);

    /// <summary>Checks lowered plan parity and exact values with runtime result carriers.</summary>
    /// <param name="insert">Optional fixture data.</param>
    /// <param name="expected">Values in projection order.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string insert, object?[] expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t(x INTEGER,y INTEGER)", CancellationToken.None);
        if (insert.Length > 0)
        {
            _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        }

        var rendered = await SqlVectorizedFixture.AssertEquivalentAsync(database, Query, SqlVectorizedFixture.Aggregate);
        await Assert.That(rendered.StartsWith('!')).IsFalse();
        var row = await database.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(expected.Length);
        var index = 0;
        foreach (var value in row.Values)
        {
            if (expected[index] is double number && double.IsNaN(number))
            {
                await Assert.That(value).IsTypeOf<double>();
                await Assert.That(double.IsNaN((double)value!)).IsTrue();
            }
            else
            {
                await Assert.That(value).IsEqualTo(expected[index]);
            }

            if (value is not null)
            {
                await Assert.That(value.GetType()).IsEqualTo(expected[index]!.GetType());
            }

            index++;
        }
    }
}
