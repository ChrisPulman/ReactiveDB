// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row and vector execution of literal text and length conjunctions.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Vector text sensor filtering")]
public class VectorTextFunctionBenchmarks
{
    /// <summary>Number of telemetry readings.</summary>
    private const int RowCount = 8192;

    /// <summary>Sums readings selected by an ordinal prefix and a Unicode character count.</summary>
    private const string Query = "SELECT SUM(reading) AS total FROM telemetry WHERE starts_with(label, 'sensor-') AND length(label) >= 8";

    /// <summary>Expected lowering decision.</summary>
    private const string ExpectedPlan = "scan, filter, aggregate";

    /// <summary>Database holding telemetry input.</summary>
    private Database _database = null!;

    /// <summary>Creates telemetry and verifies the text filter plan is selected.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The query does not lower to the expected operators.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (label VARCHAR, reading BIGINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO telemetry SELECT CASE WHEN i % 3 = 0 THEN NULL WHEN i % 2 = 0 THEN 'sensor-active' ELSE 'idle' END, i FROM range({RowCount}) t(i)",
            CancellationToken.None);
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

            throw new InvalidOperationException("Text-filtered telemetry reduction did not lower as expected.");
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = mode;
        }
    }

    /// <summary>Materializes text-filtered telemetry using the row reference engine.</summary>
    /// <returns>Aggregate result rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowReference() => RunAsync(false);

    /// <summary>Materializes the identical query using lowered vector kernels.</summary>
    /// <returns>Aggregate result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> LoweredVector() => RunAsync(true);

    /// <summary>Runs the shared query while restoring the caller's execution settings.</summary>
    /// <param name="lowered">Whether vector lowering is enabled.</param>
    /// <returns>Materialized aggregate row.</returns>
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
