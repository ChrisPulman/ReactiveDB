// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks variance and standard deviation reductions.</summary>
public sealed class DispersionTests
{
    /// <summary>Expected sample variance.</summary>
    private const double Two = 2.0;

    /// <summary>Expected population variance of four consecutive integers.</summary>
    private const double PopulationFour = 1.25;

    /// <summary>Expected sample variance of four consecutive integers.</summary>
    private const double SampleFour = 1.6666666666666667;

    /// <summary>Floating-point comparison tolerance.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Expected population result column.</summary>
    private const string Pop = "pop";

    /// <summary>Expected sample result column.</summary>
    private const string Sample = "sample";

    /// <summary>Population deviation result column.</summary>
    private const string PopDeviation = "pop_deviation";

    /// <summary>Sample deviation result column.</summary>
    private const string SampleDeviation = "sample_deviation";

    /// <summary>Checks aliases, null filtering, and double result types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobalAndAliases()
    {
        const string sql = "SELECT var_pop(v) AS pop, var_samp(v) AS sample, variance(v) AS variance_value, "
            + "stddev_pop(v) AS pop_deviation, stddev_samp(v) AS sample_deviation, stddev(v) AS deviation "
            + "FROM (VALUES (1), (3), (NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in row.Values)
        {
            await Assert.That(value).IsTypeOf<double>();
        }

        await Assert.That(row[Pop]).IsEqualTo(1.0);
        await Assert.That(row[Sample]).IsEqualTo(Two);
        await Assert.That(row["variance_value"]).IsEqualTo(Two);
        await Assert.That(row[PopDeviation]).IsEqualTo(1.0);
        await Assert.That(row[SampleDeviation]).IsEqualTo(Math.Sqrt(Two));
        await Assert.That(row["deviation"]).IsEqualTo(Math.Sqrt(Two));
        const string decimals = "SELECT var_pop(v) AS pop FROM (VALUES (1.0), (3.0)) t(v)";
        var decimalRow = await new Database().Current.QuerySql(decimals, CancellationToken.None).SingleAsync();
        await Assert.That(decimalRow[Pop]).IsTypeOf<double>();
        await Assert.That(decimalRow[Pop]).IsEqualTo(1.0);
    }

    /// <summary>Tests empty, all-null, and single-value reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndSingleton()
    {
        const string sql = "SELECT var_pop(i) AS pop, var_samp(i) AS sample, stddev_pop(i) AS pop_deviation, "
            + "stddev_samp(i) AS sample_deviation FROM range(0) t(i)";
        var snapshot = new Database().Current;
        var empty = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        foreach (var value in empty.Values)
        {
            await Assert.That(value).IsNull();
        }

        const string one = "SELECT var_pop(v) AS pop, var_samp(v) AS sample, stddev_pop(v) AS pop_deviation, "
            + "stddev_samp(v) AS sample_deviation FROM (VALUES (NULL), (7)) t(v)";
        var singleton = await snapshot.QuerySql(one, CancellationToken.None).SingleAsync();
        await Assert.That(singleton[Pop]).IsEqualTo(0.0);
        await Assert.That(singleton[Sample]).IsNull();
        await Assert.That(singleton[PopDeviation]).IsEqualTo(0.0);
        await Assert.That(singleton[SampleDeviation]).IsNull();
        const string range = "SELECT var_pop(i) AS pop, var_samp(i) AS sample FROM range(1) t(i)";
        var singleRange = await snapshot.QuerySql(range, CancellationToken.None).SingleAsync();
        await Assert.That(singleRange[Pop]).IsEqualTo(0.0);
        await Assert.That(singleRange[Sample]).IsNull();
        var allNull = await snapshot.QuerySql("SELECT var_pop(v) AS pop FROM (VALUES (NULL), (NULL)) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(allNull[Pop]).IsNull();
    }

    /// <summary>Applies grouping, distinct and filters before calculating moments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedFilteredDistinct()
    {
        const string sql = "SELECT g, var_pop(DISTINCT v) FILTER (WHERE v > 0) AS pop, "
            + "variance(v) FILTER (WHERE v > 0) AS sample FROM "
            + "(VALUES ('a',1), ('a',1), ('a',3), ('a',NULL), ('b',4), ('b',4)) t(g,v) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Pop]).IsEqualTo(1.0);
        const double repeatedSample = 1.3333333333333333;
        await Assert.That(Math.Abs((double)rows[0][Sample]! - repeatedSample) < Tolerance).IsTrue();
        await Assert.That(rows[1][Pop]).IsEqualTo(0.0);
        await Assert.That(rows[1][Sample]).IsEqualTo(0.0);
    }

    /// <summary>Computes grouped and sliding window results from each frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT id, var_pop(v) OVER (PARTITION BY g) AS grouped, "
            + "var_samp(v) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS sample, "
            + "stddev_pop(DISTINCT v) FILTER (WHERE v > 0) OVER (PARTITION BY g) AS filtered "
            + "FROM (VALUES (1,'a',1), (2,'a',3), (3,'a',NULL), (4,'b',7)) t(id,g,v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["grouped"]).IsEqualTo(1.0);
        await Assert.That(rows[0][Sample]).IsNull();
        await Assert.That(rows[1][Sample]).IsEqualTo(Two);
        await Assert.That(rows[2][Sample]).IsNull();
        await Assert.That(rows[0]["filtered"]).IsEqualTo(1.0);
        await Assert.That(rows[3]["grouped"]).IsEqualTo(0.0);
    }

    /// <summary>Preserves small variance around large offsets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeOffset()
    {
        const string sql = "SELECT var_pop(v) AS pop, var_samp(v) AS sample FROM (VALUES (1000000000000), (1000000000002)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Pop]).IsEqualTo(1.0);
        await Assert.That(row[Sample]).IsEqualTo(Two);
    }

    /// <summary>Checks range shortcuts against both expected values and a forced scan.</summary>
    /// <param name="series">Integer series.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("range(4)")]
    [Arguments("range(3, -1, -1)")]
    public async Task RangeShortcut(string series)
    {
        var sql = $"SELECT var_pop(i) AS pop, var_samp(i) AS sample, stddev_pop(i) AS pop_deviation, stddev_samp(i) AS sample_deviation FROM {series} t(i)";
        var snapshot = new Database().Current;
        var direct = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        var scan = await snapshot.QuerySql($"{sql} WHERE i IS NOT NULL", CancellationToken.None).SingleAsync();
        await Assert.That(Math.Abs((double)direct[Pop]! - PopulationFour) < Tolerance).IsTrue();
        await Assert.That(Math.Abs((double)direct[Sample]! - SampleFour) < Tolerance).IsTrue();
        foreach (var value in scan)
        {
            await Assert.That(Math.Abs((double)direct[value.Key]! - (double)value.Value!) < Tolerance).IsTrue();
        }
    }

    /// <summary>Checks list aliases and generic list aggregation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListAliases()
    {
        const string sql = "SELECT list_var_pop([1,NULL,3]) AS pop, list_var_samp([1,3]) AS sample, "
            + "list_variance([1,3]) AS variance_value, list_stddev_pop([1,3]) AS pop_deviation, "
            + "list_stddev_samp([1,3]) AS sample_deviation, list_stddev([1,3]) AS deviation, "
            + "list_aggregate([1,3], 'var_pop') AS aggregate_value, list_aggregate([1,3], 'stddev_samp') AS aggregate_deviation, "
            + "list_var_pop([]) AS empty, list_var_pop(NULL) AS missing, list_var_samp([1]) AS singleton";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Pop]).IsEqualTo(1.0);
        await Assert.That(row[Sample]).IsEqualTo(Two);
        await Assert.That(row["variance_value"]).IsEqualTo(Two);
        await Assert.That(row[PopDeviation]).IsEqualTo(1.0);
        await Assert.That(row[SampleDeviation]).IsEqualTo(Math.Sqrt(Two));
        await Assert.That(row["deviation"]).IsEqualTo(Math.Sqrt(Two));
        await Assert.That(row["aggregate_value"]).IsEqualTo(1.0);
        await Assert.That(row["aggregate_deviation"]).IsEqualTo(Math.Sqrt(Two));
        await Assert.That(row["empty"]).IsNull();
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["singleton"]).IsNull();
    }
}
