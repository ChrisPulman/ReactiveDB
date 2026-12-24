// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized ungrouped integer dispersion aggregates.</summary>
public sealed class SqlIntegerStatisticsDispersionTests
{
    /// <summary>Rows across several vector batches.</summary>
    private const int RowCount = 6000;

    /// <summary>Non-null rows in the repeating input.</summary>
    private const int NonNullCount = 4000;

    /// <summary>Sum of non-null inputs.</summary>
    private const decimal ExpectedSum = 8000M;

    /// <summary>Comparison tolerance for floating-point reductions.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>Sample variance expectation selector.</summary>
    private const int SampleVariance = 1;

    /// <summary>Sample standard deviation expectation selector.</summary>
    private const int SampleDeviation = 2;

    /// <summary>Standard error expectation selector.</summary>
    private const int StandardError = 3;

    /// <summary>Row and both lowered execution modes.</summary>
    private static readonly (bool Enabled, VectorExecution Mode)[] Modes =
    [
        (false, VectorExecution.Vector),
        (true, VectorExecution.Scalar),
        (true, VectorExecution.Vector),
    ];

    /// <summary>All dispersion aliases coexist with SUM and COUNT over regularly null integer rows.</summary>
    /// <param name="function">Dispersion aggregate name.</param>
    /// <param name="expectation">Expected statistic selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("var_pop", 0)]
    [Arguments("variance_pop", 0)]
    [Arguments("var_samp", SampleVariance)]
    [Arguments("var_sample", SampleVariance)]
    [Arguments("variance", SampleVariance)]
    [Arguments("stddev_pop", 0)]
    [Arguments("stddev_samp", SampleDeviation)]
    [Arguments("stddev", SampleDeviation)]
    [Arguments("sem", StandardError)]
    public async Task DirectColumnAggregates(string function, int expectation)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (v INTEGER)", token);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN NULL WHEN i % 3 = 1 THEN 1 ELSE 3 END FROM range(6000) r(i)",
            token);
        var sql = $"SELECT {function}(v) AS dispersion, SUM(v) AS total, COUNT(v) AS present, COUNT(*) AS all_rows FROM t";
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized))
            .IsEqualTo(SqlVectorizedFixture.Aggregate);
        const double sample = (double)NonNullCount / (NonNullCount - 1);
        var expected = expectation switch
        {
            SampleVariance => sample,
            SampleDeviation => Math.Sqrt(sample),
            StandardError => Math.Sqrt(sample) / Math.Sqrt(NonNullCount),
            _ => 1D,
        };
        foreach (var (enabled, mode) in Modes)
        {
            var row = await RunAsync(db, sql, enabled, mode);
            await Assert.That(row["dispersion"]).IsTypeOf<double>();
            await Assert.That(Math.Abs((double)row["dispersion"]! - expected)).IsLessThan(Tolerance);
            await Assert.That(row["total"]).IsEqualTo(ExpectedSum);
            await Assert.That(row["present"]).IsEqualTo((long)NonNullCount);
            await Assert.That(row["all_rows"]).IsEqualTo((long)RowCount);
        }
    }

    /// <summary>Runs one aggregate query with the requested execution mode.</summary>
    /// <param name="database">Fixture database.</param>
    /// <param name="sql">SQL query.</param>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <param name="mode">Lowered execution mode.</param>
    /// <returns>The aggregate row.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> RunAsync(Database database, string sql, bool enabled, VectorExecution mode)
    {
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = mode;
        try
        {
            return await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }
}
