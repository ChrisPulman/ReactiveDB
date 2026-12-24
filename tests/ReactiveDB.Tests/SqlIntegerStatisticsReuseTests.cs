// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks prepared integer statistics use independent reduction state for every execution.</summary>
public sealed class SqlIntegerStatisticsReuseTests
{
    /// <summary>Ordinary sum projection.</summary>
    private const string TotalColumn = "total";

    /// <summary>Ordinary count projection.</summary>
    private const string CountColumn = "count";

    /// <summary>Second group key.</summary>
    private const int SecondGroup = 2;

    /// <summary>Key with no matching rows.</summary>
    private const int MissingGroup = 3;

    /// <summary>First group's population variance.</summary>
    private const double FirstVariance = 2D / 3D;

    /// <summary>First group's population covariance.</summary>
    private const double FirstCovariance = 4D / 3D;

    /// <summary>First group's regression slope.</summary>
    private const double FirstSlope = 2D;

    /// <summary>Second group's population variance.</summary>
    private const double SecondVariance = 25D;

    /// <summary>Prepared direct integer statistics coexist with ordinary reductions across populated and empty bindings.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ParameterBindingsResetPairedDispersionAndRegularReductions()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE observations (g INTEGER, x INTEGER, y INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO observations VALUES (1,1,2),(1,2,4),(1,3,6),(2,10,7),(2,20,7)",
            CancellationToken.None);
        var template = SqlParameters.Prepare(
            "SELECT var_pop(x) AS variance, covar_pop(y,x) AS covariance, regr_slope(y,x) AS slope, "
            + "SUM(x) AS total, COUNT(*) AS count FROM observations WHERE g = ?");
        var snapshot = database.Current;
        var plan = await SqlVectorizedFixture.PlanAsync(
            database,
            "EXPLAIN SELECT var_pop(x), covar_pop(y,x), regr_slope(y,x), SUM(x), COUNT(*) FROM observations WHERE g = 1",
            SqlVectorizedFixture.Vectorized);
        await Assert.That(plan).IsEqualTo(SqlVectorizedFixture.FilteredAggregate);
        var first = await template.Bind(1).Query(snapshot, CancellationToken.None).SingleAsync();
        var second = await template.Bind(SecondGroup).Query(snapshot, CancellationToken.None).SingleAsync();
        var empty = await template.Bind(MissingGroup).Query(snapshot, CancellationToken.None).SingleAsync();
        var replay = await template.Bind(1).Query(snapshot, CancellationToken.None).SingleAsync();
        await CheckAsync(first, FirstVariance, FirstCovariance, FirstSlope);
        await CheckAsync(second, SecondVariance, 0D, 0D);
        foreach (var column in first.Keys)
        {
            await Assert.That(replay[column]).IsEqualTo(first[column]);
        }

        foreach (var column in new[] { "variance", "covariance", "slope", "total" })
        {
            await Assert.That(empty[column]).IsNull();
        }

        const decimal firstSum = 6;
        const decimal secondSum = 30;
        const long firstCount = 3;
        await Assert.That(first[TotalColumn]).IsEqualTo(firstSum);
        await Assert.That(second[TotalColumn]).IsEqualTo(secondSum);
        await Assert.That(first[CountColumn]).IsEqualTo(firstCount);
        await Assert.That(second[CountColumn]).IsEqualTo((long)SecondGroup);
        await Assert.That(empty[CountColumn]).IsEqualTo(0L);
    }

    /// <summary>Checks the three statistical result slots.</summary>
    /// <param name="row">Result row.</param>
    /// <param name="variance">Expected variance.</param>
    /// <param name="covariance">Expected covariance.</param>
    /// <param name="slope">Expected slope.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?> row, double variance, double covariance, double slope)
    {
        await Assert.That(row["variance"]).IsEqualTo(variance);
        await Assert.That(row["covariance"]).IsEqualTo(covariance);
        await Assert.That(row["slope"]).IsEqualTo(slope);
    }
}
