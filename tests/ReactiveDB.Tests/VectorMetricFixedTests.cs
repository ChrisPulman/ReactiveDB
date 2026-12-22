// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extreme vector metrics in fixed-size SQL arrays.</summary>
public sealed class VectorMetricFixedTests
{
    /// <summary>Expected norm of the large vector.</summary>
    private const double LargeDistance = 5e200;

    /// <summary>Expected norm of the small vector.</summary>
    private const double SmallDistance = 5e-200;

    /// <summary>Relative comparison tolerance.</summary>
    private const double Tolerance = 1e-14;

    /// <summary>Expected count of non-null vectors.</summary>
    private const long NonNullCount = 2L;

    /// <summary>Fixed arrays retain finite extreme norms through nested scalar expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedArrayDistanceAndNestedExpressions()
    {
        var db = await FixtureAsync();
        const string sql = "SELECT id, array_distance(v, [0e0,0e0]) AS distance, "
            + "abs(array_distance(v, [0e0,0e0])) AS nested, array_cosine_similarity(v, v) AS similarity FROM vectors WHERE id < 3 ORDER BY id";
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)NonNullCount);
        await AssertRelativeAsync(rows[0]["distance"], LargeDistance);
        await AssertRelativeAsync(rows[0]["nested"], LargeDistance);
        await AssertRelativeAsync(rows[1]["distance"], SmallDistance);
        await AssertRelativeAsync(rows[1]["nested"], SmallDistance);
        await AssertRelativeAsync(rows[0]["similarity"], 1D);
        await AssertRelativeAsync(rows[1]["similarity"], 1D);
    }

    /// <summary>Aggregates computed vector distances while preserving null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputedDistancesFeedAggregates()
    {
        var db = await FixtureAsync();
        const string sql = "SELECT COUNT(array_distance(v, [0e0,0e0])) AS n, "
            + "SUM(array_distance(v, [0e0,0e0])) FILTER (WHERE id = 1) AS large_value, "
            + "SUM(array_distance(v, [0e0,0e0])) FILTER (WHERE id = 2) AS small_value FROM vectors";
        var row = await db.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(NonNullCount);
        await AssertRelativeAsync(row["large_value"], LargeDistance);
        await AssertRelativeAsync(row["small_value"], SmallDistance);
    }

    /// <summary>Creates fixed-size vectors at magnitudes that overflow or underflow naive squaring.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> FixtureAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE vectors (id INTEGER, v DOUBLE[2])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO vectors VALUES (1, [3e200,4e200]), (2, [3e-200,4e-200]), (3, NULL)", token);
        return db;
    }

    /// <summary>Checks a finite result against an independently specified relative expectation.</summary>
    /// <param name="value">SQL result.</param>
    /// <param name="expected">Expected nonzero value.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRelativeAsync(object? value, double expected)
    {
        var actual = await Assert.That(value).IsTypeOf<double>();
        await Assert.That(double.IsFinite(actual)).IsTrue();
        await Assert.That(Math.Abs((actual / expected) - 1D)).IsLessThan(Tolerance);
    }
}
