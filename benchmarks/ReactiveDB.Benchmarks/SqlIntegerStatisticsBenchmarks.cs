// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct INTEGER dispersion and paired SQL reductions across row and batch plans.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL exact integer statistics")]
public class SqlIntegerStatisticsBenchmarks
{
    /// <summary>Number of telemetry samples.</summary>
    private const int RowCount = 8192;

    /// <summary>Response slope in the deterministic telemetry fixture.</summary>
    private const int Slope = 3;

    /// <summary>Identical direct-column reduction query for every execution path.</summary>
    private const string Query = "SELECT VAR_POP(x) AS variance, VAR_SAMP(x) AS sample, COVAR_POP(x,y) AS covariance, "
        + "CORR(x,y) AS correlation, REGR_SLOPE(y,x) AS slope FROM telemetry";

    /// <summary>Translation of both coordinates preserves dispersion, covariance and slope.</summary>
    private const string Translated = "SELECT VAR_POP(x + 1) AS variance, VAR_SAMP(x + 1) AS sample, COVAR_POP(x + 1,y - 1) AS covariance, "
        + "CORR(x + 1,y - 1) AS correlation, REGR_SLOPE(y - 1,x + 1) AS slope FROM telemetry";

    /// <summary>Database containing explicitly typed integer columns.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets whether to translate coordinates before reduction.</summary>
    [Params(false, true)]
    public bool Computed { get; set; }

    /// <summary>Gets or sets whether to accumulate two independent sensor groups.</summary>
    [Params(false, true)]
    public bool Grouped { get; set; }

    /// <summary>Checks one floating-point result against its independently calculated expectation.</summary>
    /// <param name="actual">Materialized SQL value.</param>
    /// <param name="expected">Expected mathematical result.</param>
    /// <exception cref="InvalidOperationException">The reduction differs from its expected value.</exception>
    public static void Verify(object? actual, double expected)
    {
        const double tolerance = 1E-10;
        if (actual is not double value || !double.IsFinite(value) || Math.Abs(value - expected) > Math.Max(1D, Math.Abs(expected)) * tolerance)
        {
            throw new InvalidOperationException("Unexpected SQL integer statistics result.");
        }
    }

    /// <summary>Creates INTEGER telemetry and verifies dispersion and paired results on every path.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int sensorCount = 2;
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (x INTEGER, y INTEGER, sensor INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO telemetry SELECT CAST(i AS INTEGER), CAST(i * {Slope} + 1 AS INTEGER), CASE WHEN i < {RowCount / sensorCount} THEN 0 ELSE 1 END FROM range({RowCount}) t(i)",
            CancellationToken.None);
        const int varianceDivisor = 12;
        var count = Grouped ? RowCount / sensorCount : RowCount;
        var variance = (((double)count * count) - 1) / varianceDivisor;
        foreach (var row in new[] { await RowEngine(), await ScalarBatch(), await VectorBatch() })
        {
            Verify(row["variance"], variance);
            Verify(row["sample"], variance * count / (count - 1));
            Verify(row["covariance"], variance * Slope);
            Verify(row["correlation"], 1);
            Verify(row["slope"], Slope);
        }
    }

    /// <summary>Executes all reductions with row interpretation forced.</summary>
    /// <returns>Materialized reduction row.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>> RowEngine() => RunAsync(false, VectorExecution.Scalar);

    /// <summary>Executes the same reductions through scalar batch kernels.</summary>
    /// <returns>Materialized reduction row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>> ScalarBatch() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Executes the same reductions through vector batch kernels.</summary>
    /// <returns>Materialized reduction row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>> VectorBatch() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Runs the common SQL and restores the caller's execution settings.</summary>
    /// <param name="lowered">Whether batch lowering is enabled.</param>
    /// <param name="mode">Requested batch implementation.</param>
    /// <returns>Materialized reduction row.</returns>
    private async Task<IReadOnlyDictionary<string, object?>> RunAsync(bool lowered, VectorExecution mode)
    {
        var enabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = mode;
            var sql = Computed ? Translated : Query;
            return await _database.Current.QuerySql(Grouped ? $"{sql} GROUP BY sensor HAVING sensor = 0" : sql, CancellationToken.None).SingleAsync();
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
