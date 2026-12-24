// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered integer statistics against exact references rather than unstable row arithmetic.</summary>
public sealed class SqlIntegerStatisticsPrecisionTests
{
    /// <summary>Relative tolerance for the final floating-point conversion.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Direct INTEGER columns retain small variance near the positive storage limit.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task HighOffsetVarianceRetainsCenteredSquares()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE samples (x INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (2147483647),(2147483646),(2147483645)", CancellationToken.None);
        const string sql = "SELECT VAR_POP(x) AS population, VAR_SAMP(x) AS sample FROM samples";
        var row = await VectorRowAsync(database, sql);
        const double centeredSquares = 2D;
        const double count = 3D;
        const double population = centeredSquares / count;
        await CloseAsync(row["population"], population);
        await CloseAsync(row["sample"], 1D);
    }

    /// <summary>Both signed extremes remain exact until the centered numerator is formed.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SignedExtremesVarianceUsesExactIntegerNumerator()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE samples (x INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO samples VALUES (-2147483648),(2147483647)", CancellationToken.None);
        const string sql = "SELECT VAR_POP(x) AS population, VAR_SAMP(x) AS sample FROM samples";
        var row = await VectorRowAsync(database, sql);
        var distance = (Int128)int.MaxValue - int.MinValue;
        var square = distance * distance;
        const double populationDivisor = 4D;
        const double sampleDivisor = 2D;
        await CloseAsync(row["population"], (double)square / populationDivisor);
        await CloseAsync(row["sample"], (double)square / sampleDivisor);
    }

    /// <summary>A tiny nonzero intercept survives cancellation between large predictor and response means.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TinyInterceptRetainsExactRationalNumerator()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE pairs (x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO pairs VALUES (0,0),(1,1),(2147483647,2147483646)", CancellationToken.None);
        const string sql = "SELECT REGR_INTERCEPT(y,x) AS intercept, REGR_SLOPE(y,x) AS slope FROM pairs";
        var row = await VectorRowAsync(database, sql);
        var maximum = (Int128)int.MaxValue;
        const int factor = 2;
        var denominator = factor * ((maximum * maximum) - maximum + 1);
        var expectedIntercept = (double)(maximum - 1) / (double)denominator;
        var slopeNumerator = (factor * maximum * maximum) - (factor * factor * maximum) + (factor + 1);
        await CloseAsync(row["intercept"], expectedIntercept);
        await CloseAsync(row["slope"], (double)slopeNumerator / (double)denominator);
    }

    /// <summary>Requires the aggregate batch path and evaluates only vector execution.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="sql">Direct-column statistical query.</param>
    /// <returns>Single vector result row.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> VectorRowAsync(Database database, string sql)
    {
        SqlVectorization.Enabled = true;
        SqlVectorization.Mode = VectorExecution.Vector;
        try
        {
            var plan = await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized);
            await Assert.That(plan).IsEqualTo(SqlVectorizedFixture.Aggregate);
            return await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Uses relative error even for tiny nonzero expected statistics.</summary>
    /// <param name="actual">Computed SQL value.</param>
    /// <param name="expected">Exact-rational reference converted at the final step.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CloseAsync(object? actual, double expected)
    {
        await Assert.That(actual is double).IsTrue();
        var error = Math.Abs((double)actual! - expected);
        await Assert.That(error).IsLessThanOrEqualTo(Math.Abs(expected) * Tolerance);
    }
}
