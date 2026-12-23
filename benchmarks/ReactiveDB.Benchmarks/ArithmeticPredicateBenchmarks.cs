// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares computed numeric predicates and aggregate-local arithmetic filters across SQL execution paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arithmetic predicate telemetry")]
public class ArithmeticPredicateBenchmarks
{
    /// <summary>Number of telemetry readings.</summary>
    private const int RowCount = 8192;

    /// <summary>Identical filtered query used by every execution path.</summary>
    private const string Query = "SELECT SUM(reading) FILTER (WHERE reading % 17 < 7) AS total FROM telemetry WHERE reading * 2 >= 8192";

    /// <summary>Database holding the telemetry input.</summary>
    private Database _database = null!;

    /// <summary>Checks the independently calculated total of the arithmetic-selected readings.</summary>
    /// <param name="rows">Materialized filtered results.</param>
    /// <exception cref="InvalidOperationException">The selected telemetry total differs.</exception>
    public static void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        long total = 0;
        foreach (var row in rows)
        {
            total += Convert.ToInt64(row["total"], CultureInfo.InvariantCulture);
        }

        long expected = 0;
        const int divisor = 17;
        const int threshold = 7;
        const int multiplier = 2;
        for (var reading = 0; reading < RowCount; reading++)
        {
            if (reading * multiplier >= RowCount && reading % divisor < threshold)
            {
                expected += reading;
            }
        }

        if (total != expected)
        {
            throw new InvalidOperationException("Unexpected arithmetic-filtered telemetry sum.");
        }
    }

    /// <summary>Creates telemetry and checks the sum on all measured execution paths.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (reading BIGINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO telemetry SELECT i FROM range({RowCount}) t(i)",
            CancellationToken.None);
        Verify(await RowEngine());
        Verify(await Scalar());
        Verify(await AutoVector());
    }

    /// <summary>Materializes filtered sums through the row interpreter.</summary>
    /// <returns>Filtered telemetry rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowEngine() => RunAsync(false, VectorExecution.Scalar);

    /// <summary>Materializes filtered sums through lowered scalar kernels.</summary>
    /// <returns>Filtered telemetry rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Scalar() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Materializes filtered sums through automatic vector kernels.</summary>
    /// <returns>Filtered telemetry rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> AutoVector() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Executes the query and restores the caller's execution settings.</summary>
    /// <param name="lowered">Whether lowering is enabled.</param>
    /// <param name="mode">Kernel execution mode.</param>
    /// <returns>Materialized filtered rows.</returns>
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
