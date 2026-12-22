// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares Boolean filtering and nullable Boolean grouping across SQL execution paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Boolean grouped telemetry")]
public class BooleanVectorBenchmarks
{
    /// <summary>Number of telemetry readings.</summary>
    private const int RowCount = 8192;

    /// <summary>Number of selected even-numbered readings.</summary>
    private const int SelectedCount = RowCount / 2;

    /// <summary>Identical grouped query used by every execution path.</summary>
    private const string Query = "SELECT flag, SUM(reading) AS total FROM telemetry WHERE active GROUP BY flag";

    /// <summary>Database holding the telemetry input.</summary>
    private Database _database = null!;

    /// <summary>Checks the independently calculated total of all selected even readings.</summary>
    /// <param name="rows">Materialized grouped results.</param>
    /// <exception cref="InvalidOperationException">The selected telemetry total differs.</exception>
    public static void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        long total = 0;
        foreach (var row in rows)
        {
            total += Convert.ToInt64(row["total"], CultureInfo.InvariantCulture);
        }

        if (total != (long)SelectedCount * (SelectedCount - 1))
        {
            throw new InvalidOperationException("Unexpected Boolean-filtered telemetry sum.");
        }
    }

    /// <summary>Creates telemetry and checks the sum on all measured execution paths.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (active BOOLEAN, flag BOOLEAN, reading BIGINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO telemetry SELECT i % 2 = 0, CASE WHEN i % 3 = 0 THEN NULL ELSE i % 4 = 0 END, i FROM range({RowCount}) t(i)",
            CancellationToken.None);
        Verify(await RowEngine());
        Verify(await Scalar());
        Verify(await AutoVector());
    }

    /// <summary>Materializes grouped sums through the row interpreter.</summary>
    /// <returns>Grouped telemetry rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowEngine() => RunAsync(false, VectorExecution.Scalar);

    /// <summary>Materializes grouped sums through lowered scalar kernels.</summary>
    /// <returns>Grouped telemetry rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Scalar() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Materializes grouped sums through automatic vector kernels.</summary>
    /// <returns>Grouped telemetry rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> AutoVector() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Executes the query and restores the caller's execution settings.</summary>
    /// <param name="lowered">Whether lowering is enabled.</param>
    /// <param name="mode">Kernel execution mode.</param>
    /// <returns>Materialized grouped rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> RunAsync(bool lowered, VectorExecution mode)
    {
        var enabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = mode;
            return await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
