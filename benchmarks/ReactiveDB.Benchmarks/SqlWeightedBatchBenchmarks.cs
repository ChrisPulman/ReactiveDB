// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures weighted reductions over four batches of interleaved sensor readings.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL weighted averages")]
public class SqlWeightedBatchBenchmarks
{
    /// <summary>Fixed sample count divisible by four.</summary>
    private const int Samples = 8192;

    /// <summary>Weighted reductions with shared and computed inputs.</summary>
    private const string Query = "SELECT WAVG(x,w) AS a,WEIGHTED_AVG(x + 1,w * 2) AS b FROM telemetry";

    /// <summary>Typed telemetry database.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets whether to aggregate by sensor.</summary>
    [Params(false, true)]
    public bool Grouped { get; set; }

    /// <summary>Creates repeating pairs of readings with weights one and three.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (sensor INTEGER,x INTEGER,w DOUBLE)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO telemetry SELECT i % 2, CASE WHEN i % 4 < 2 THEN 2 ELSE 4 END, CASE WHEN i % 4 < 2 THEN 1 ELSE 3 END FROM range({Samples}) t(i)",
            CancellationToken.None);
        const double expected = 3.5;
        foreach (var row in new[] { await RowEngine(), await Batch() })
        {
            SqlIntegerStatisticsBenchmarks.Verify(row["a"], expected);
            SqlIntegerStatisticsBenchmarks.Verify(row["b"], expected + 1);
        }
    }

    /// <summary>Measures the row implementation.</summary>
    /// <returns>Materialized weighted means.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>> RowEngine() => RunAsync(false);

    /// <summary>Measures the batch implementation.</summary>
    /// <returns>Materialized weighted means.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>> Batch() => RunAsync(true);

    /// <summary>Executes the same weighted expressions in both modes.</summary>
    /// <param name="enabled">Whether batch lowering is enabled.</param>
    /// <returns>Materialized weighted means.</returns>
    private async Task<IReadOnlyDictionary<string, object?>> RunAsync(bool enabled)
    {
        var previous = SqlVectorization.Enabled;
        try
        {
            SqlVectorization.Enabled = enabled;
            var sql = Grouped ? $"{Query} GROUP BY sensor HAVING sensor = 0" : Query;
            return await _database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previous;
        }
    }
}
