// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares materialized quotient and remainder projections across execution paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Batch quotient and remainder")]
public class BatchQuotientBenchmarks
{
    /// <summary>Number of input rows.</summary>
    private const int RowCount = 4096;

    /// <summary>Projection shared by all execution paths.</summary>
    private const string Query = "SELECT n // divisor AS quotient, n % divisor AS remainder, d % fraction AS floating_remainder FROM t";

    /// <summary>Database holding typed operands.</summary>
    private Database _database = null!;

    /// <summary>Creates typed operands outside the timed operation.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (n INTEGER, divisor INTEGER, d DOUBLE, fraction DOUBLE)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CAST(i - 2048 AS INTEGER), CAST(i % 31 + 1 AS INTEGER), (i - 2048) / 8.0, 2.5 FROM range({RowCount}) r(i)",
            CancellationToken.None);
    }

    /// <summary>Materializes quotient and remainder using the row interpreter.</summary>
    /// <returns>Materialized result count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false, VectorExecution.Scalar);

    /// <summary>Materializes quotient and remainder using scalar batch kernels.</summary>
    /// <returns>Materialized result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ScalarBatch() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Materializes quotient and remainder using vector batch kernels.</summary>
    /// <returns>Materialized result count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> VectorizedBatch() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Executes the shared projection and restores the previous execution settings.</summary>
    /// <param name="lowered">Whether batch lowering is enabled.</param>
    /// <param name="mode">Requested kernel mode.</param>
    /// <returns>Materialized result count.</returns>
    private async Task<int> RunAsync(bool lowered, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = mode;
            var rows = await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
            return rows.Length;
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
