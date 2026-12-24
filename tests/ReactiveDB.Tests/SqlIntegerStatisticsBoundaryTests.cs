// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks integer statistics across full scan batches and a partial tail.</summary>
public sealed class SqlIntegerStatisticsBoundaryTests
{
    /// <summary>Rows in two full batches and a partial third batch.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 2) + 17;

    /// <summary>Relative tolerance for floating-point result projection.</summary>
    private const double Tolerance = 0.00000001;

    /// <summary>Direct integer dispersion and paired statistics agree with independent scalar totals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StatisticsAcrossBatches()
    {
        const string sql = "SELECT VAR_POP(a) AS vp, VAR_SAMP(a) AS vs, STDDEV_POP(a) AS dp, STDDEV_SAMP(a) AS ds, "
            + "COVAR_POP(k, a) AS cp, COVAR_SAMP(k, a) AS cs, REGR_COUNT(k, a) AS n, "
            + "REGR_SXX(k, a) AS xx, REGR_SYY(k, a) AS yy, REGR_SXY(k, a) AS xy, "
            + "CORR(k, a) AS correlation, REGR_SLOPE(k, a) AS slope, REGR_INTERCEPT(k, a) AS intercept FROM t";
        var database = await SqlVectorizedFixture.CreateAsync(RowCount);
        var reference = Calculate();
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var row = rows[0];
        await CheckAsync(row, "vp", reference.UnarySquare / reference.UnaryCount);
        await CheckAsync(row, "vs", reference.UnarySquare / (reference.UnaryCount - 1));
        await CheckAsync(row, "dp", Math.Sqrt(reference.UnarySquare / reference.UnaryCount));
        await CheckAsync(row, "ds", Math.Sqrt(reference.UnarySquare / (reference.UnaryCount - 1)));
        await CheckPairsAsync(row, reference);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN ANALYZE {sql}", SqlVectorizedFixture.Vectorized)).IsEqualTo(SqlVectorizedFixture.Aggregate);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN ANALYZE {sql}", "vectorized_batches")).IsEqualTo("3");
    }

    /// <summary>Checks all paired projections using complete-pair centered totals.</summary>
    /// <param name="row">Query result.</param>
    /// <param name="reference">Independent scalar totals.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckPairsAsync(IReadOnlyDictionary<string, object?> row, Reference reference)
    {
        var slopeEstimate = reference.Products / reference.SquareX;
        await Assert.That(Convert.ToInt64(row["n"], CultureInfo.InvariantCulture)).IsEqualTo(reference.PairCount);
        await CheckAsync(row, "cp", reference.Products / reference.PairCount);
        await CheckAsync(row, "cs", reference.Products / (reference.PairCount - 1));
        await CheckAsync(row, "xx", reference.SquareX);
        await CheckAsync(row, "yy", reference.SquareY);
        await CheckAsync(row, "xy", reference.Products);
        await CheckAsync(row, "correlation", reference.Products / Math.Sqrt(reference.SquareX * reference.SquareY));
        await CheckAsync(row, "slope", slopeEstimate);
        await CheckAsync(row, "intercept", reference.MeanY - (slopeEstimate * reference.MeanX));
    }

    /// <summary>Checks one floating-point output with a scale-aware tolerance.</summary>
    /// <param name="row">Query result.</param>
    /// <param name="name">Output alias.</param>
    /// <param name="expected">Independent expected value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?> row, string name, double expected)
    {
        await Assert.That(row[name]).IsNotNull();
        var actual = Convert.ToDouble(row[name], CultureInfo.InvariantCulture);
        await Assert.That((name, Math.Abs(actual - expected) <= Tolerance * Math.Max(1, Math.Abs(expected)))).IsEqualTo((name, true));
    }

    /// <summary>Calculates exact sums and products from the fixture's generating formulas.</summary>
    /// <returns>Scalar reference moments.</returns>
    private static Reference Calculate()
    {
        const int predictorNullPeriod = 11;
        const int predictorStride = 37;
        const int predictorPeriod = 101;
        const int predictorOffset = 50;
        const int responseNullPeriod = 17;
        const int responsePeriod = 9;
        long unaryCount = 0;
        long unarySum = 0;
        long unarySquares = 0;
        long pairCount = 0;
        long sumX = 0;
        long sumY = 0;
        long squaresX = 0;
        long squaresY = 0;
        long products = 0;
        for (var index = 0; index < RowCount; index++)
        {
            if (index % predictorNullPeriod == 0)
            {
                continue;
            }

            var predictor = ((index * predictorStride) % predictorPeriod) - predictorOffset;
            unaryCount++;
            unarySum += predictor;
            unarySquares += predictor * predictor;
            if (index % responseNullPeriod == 0)
            {
                continue;
            }

            var response = index % responsePeriod;
            pairCount++;
            sumX += predictor;
            sumY += response;
            squaresX += predictor * predictor;
            squaresY += response * response;
            products += predictor * response;
        }

        return new(
            unaryCount,
            unarySquares - ((double)unarySum * unarySum / unaryCount),
            pairCount,
            (double)sumX / pairCount,
            (double)sumY / pairCount,
            squaresX - ((double)sumX * sumX / pairCount),
            squaresY - ((double)sumY * sumY / pairCount),
            products - ((double)sumX * sumY / pairCount));
    }

    /// <summary>Reference counts, means and centered totals.</summary>
    /// <param name="UnaryCount">Non-null predictor count.</param>
    /// <param name="UnarySquare">Unary centered sum of squares.</param>
    /// <param name="PairCount">Complete pair count.</param>
    /// <param name="MeanX">Predictor mean for complete pairs.</param>
    /// <param name="MeanY">Response mean for complete pairs.</param>
    /// <param name="SquareX">Predictor centered sum of squares.</param>
    /// <param name="SquareY">Response centered sum of squares.</param>
    /// <param name="Products">Centered sum of products.</param>
    private readonly record struct Reference(long UnaryCount, double UnarySquare, long PairCount, double MeanX, double MeanY, double SquareX, double SquareY, double Products);
}
