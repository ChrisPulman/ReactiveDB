// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL execution paths for a sensor-to-threshold column comparison.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL column pair comparison")]
public class ColumnPairBenchmarks
{
    /// <summary>Global count of readings above their corresponding thresholds.</summary>
    private const string Query = "SELECT COUNT(*) AS matches FROM telemetry WHERE sensor > threshold";

    /// <summary>Expected count for the deterministic fixture.</summary>
    private const long ExpectedCount = 8184;

    /// <summary>Database holding the fixture readings.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the integral type of both columns.</summary>
    [Params("INTEGER", "BIGINT")]
    public string ColumnType { get; set; } = "INTEGER";

    /// <summary>Creates 16,384 readings and validates each execution path.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">An execution path returns an unexpected count.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync($"CREATE TABLE telemetry (sensor {ColumnType}, threshold {ColumnType})", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO telemetry SELECT i % 100, (i + 50) % 100 FROM range(16384) r(i)", CancellationToken.None);
        Validate(await ReadAsync(false, VectorExecution.Scalar));
        Validate(await ReadAsync(true, VectorExecution.Scalar));
        Validate(await ReadAsync(true, VectorExecution.Vector));
    }

    /// <summary>Measures row engine execution.</summary>
    /// <returns>Materialized aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowEngine() => ReadAsync(false, VectorExecution.Scalar);

    /// <summary>Measures lowered scalar execution.</summary>
    /// <returns>Materialized aggregate result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> LoweredScalar() => ReadAsync(true, VectorExecution.Scalar);

    /// <summary>Measures lowered vector execution.</summary>
    /// <returns>Materialized aggregate result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Vectorized() => ReadAsync(true, VectorExecution.Vector);

    /// <summary>Checks the result against the fixture count.</summary>
    /// <param name="rows">Materialized aggregate result.</param>
    /// <exception cref="InvalidOperationException">The count or result shape is unexpected.</exception>
    private static void Validate(IReadOnlyDictionary<string, object?>[] rows)
    {
        if (rows.Length != 1 || Convert.ToInt64(rows[0]["matches"], CultureInfo.InvariantCulture) != ExpectedCount)
        {
            throw new InvalidOperationException("Unexpected sensor threshold count.");
        }
    }

    /// <summary>Runs the query and restores the flow-local execution settings.</summary>
    /// <param name="enabled">Whether lowering is enabled.</param>
    /// <param name="mode">Kernel execution mode.</param>
    /// <returns>Materialized aggregate result.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool enabled, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = mode;
        try
        {
            return await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
