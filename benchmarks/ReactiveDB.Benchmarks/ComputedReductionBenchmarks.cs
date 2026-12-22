// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares grouped computed telemetry reductions on row and vector execution paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Computed grouped telemetry reductions")]
public class ComputedReductionBenchmarks
{
    /// <summary>Number of telemetry readings.</summary>
    private const int RowCount = 8192;

    /// <summary>Shared query with arithmetic, an aggregate-local mask and distinct counting.</summary>
    private const string Query = "SELECT sensor, SUM(reading * 2) FILTER (WHERE active = 1) AS total, COUNT(DISTINCT reading % 17) AS variants FROM telemetry GROUP BY sensor";

    /// <summary>Expected lowering decision.</summary>
    private const string ExpectedPlan = "scan, aggregate filter, computed input, grouped aggregate";

    /// <summary>Database holding telemetry input.</summary>
    private Database _database = null!;

    /// <summary>Creates telemetry and verifies the computed grouped plan is selected.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The query does not lower to the expected operators.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (sensor INTEGER, reading INTEGER, active INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync($"INSERT INTO telemetry SELECT i % 16, i % 101, i % 2 FROM range({RowCount}) t(i)", CancellationToken.None);
        var enabled = SqlVectorization.Enabled;
        var mode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
            var plan = await _database.Current.QuerySql($"EXPLAIN {Query}", CancellationToken.None).ToArrayAsync();
            foreach (var row in plan)
            {
                if (Equals(row["explain_key"], "vectorized") && Equals(row["explain_value"], ExpectedPlan))
                {
                    return;
                }
            }

            throw new InvalidOperationException("Computed telemetry reduction did not lower as expected.");
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = mode;
        }
    }

    /// <summary>Materializes grouped telemetry using the row reference engine.</summary>
    /// <returns>Grouped result rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowReference() => RunAsync(false);

    /// <summary>Materializes the identical query using lowered vector kernels.</summary>
    /// <returns>Grouped result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> LoweredVector() => RunAsync(true);

    /// <summary>Runs the shared query while restoring the caller's execution settings.</summary>
    /// <param name="lowered">Whether vector lowering is enabled.</param>
    /// <returns>Materialized grouped rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> RunAsync(bool lowered)
    {
        var enabled = SqlVectorization.Enabled;
        var mode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = VectorExecution.Vector;
            return await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = mode;
        }
    }
}
