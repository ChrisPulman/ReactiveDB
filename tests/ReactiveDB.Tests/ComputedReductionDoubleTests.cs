// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed DOUBLE grouping, extrema and decimal reduction conversion.</summary>
public sealed class ComputedReductionDoubleTests
{
    /// <summary>Schema for DOUBLE inputs.</summary>
    private const string Schema = "CREATE TABLE t (d DOUBLE)";

    /// <summary>Computed global reduction plan.</summary>
    private const string AggregatePlan = "scan, computed input, aggregate";

    /// <summary>Computed grouping plan.</summary>
    private const string GroupPlan = "scan, computed input, grouped aggregate";

    /// <summary>Checks nonfinite and signed zero values preserve grouping and extrema semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonfiniteComputedKeysAndExtrema()
    {
        var db = await CreateAsync();
        const string grouped = "SELECT d * 1.0 AS key, COUNT(*) AS n, COUNT(DISTINCT d * 1.0) AS distinct_values,"
            + " MIN(d * 1.0) AS lo, MAX(d * 1.0) AS hi FROM t GROUP BY d * 1.0";
        var groups = await SqlVectorizedFixture.AssertEquivalentAsync(db, grouped, GroupPlan);
        await Assert.That(groups.StartsWith('!')).IsFalse();
        await Assert.That(groups.Contains("key=Double:NaN;", StringComparison.Ordinal)).IsTrue();
        var extrema = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT COUNT(d * 1.0) AS n, MIN(d * 1.0) AS lo, MAX(d * 1.0) AS hi FROM t",
            AggregatePlan);
        await Assert.That(extrema.StartsWith('!')).IsFalse();
    }

    /// <summary>Nonfinite computed SUM and AVG preserve row-engine decimal conversion failures.</summary>
    /// <param name="reduction">Reduction whose input is converted to decimal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SUM")]
    [Arguments("AVG")]
    public async Task NonfiniteDecimalConversionFailsConsistently(string reduction)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT {reduction}(d * 1.0) AS result FROM t", AggregatePlan);
        await Assert.That(result).IsEqualTo("!OverflowException");
    }

    /// <summary>Finite computed sums retain decimal values and ignore null input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteSumConversion()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1.25), (-0.5), (NULL)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT SUM(d * 2.0) AS total FROM t", AggregatePlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.StartsWith("total=Decimal:1.5", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Repeated calculations distinguish constants whose zero sign bits differ.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OppositeSignedZeroConstantsRemainDistinct()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1), (-1), (0), (NULL)", CancellationToken.None);
        const string sql = "SELECT MIN(d * 0e0) AS positive, MIN(d * -0e0) AS negative,"
            + " MAX(d * 0e0) AS positive_max, MAX(d * -0e0) AS negative_max,"
            + " COUNT(d * 0e0) AS n FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, AggregatePlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Creates a DOUBLE corpus with repeated nonfinite values and opposite signed zeros.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (CAST('NaN' AS DOUBLE)), (CAST('NaN' AS DOUBLE)),"
            + " (CAST('Infinity' AS DOUBLE)), (CAST('-Infinity' AS DOUBLE)), (0e0), (-0e0), (NULL)",
            CancellationToken.None);
        return db;
    }
}
