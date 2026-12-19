// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares scalar and batch direct-column projections.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL vectorized scans")]
public class SqlVectorizedScanBenchmarks
{
    /// <summary>Input database.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the SQL shape.</summary>
    [Params("SELECT a, b FROM t", "SELECT a, b FROM t WHERE a > 10 AND b < 50000", "SELECT b FROM t WHERE a > 10 LIMIT 100 OFFSET 2000")]
    public string Query { get; set; } = "SELECT a, b FROM t";

    /// <summary>Creates input rows.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 101 END, i FROM range(65536) r(i)", CancellationToken.None);
    }

    /// <summary>Runs ordinary scalar projection.</summary>
    /// <returns>Result count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false);

    /// <summary>Runs lowered projection.</summary>
    /// <returns>Result count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true);

    /// <summary>Consumes one query using the selected engine.</summary>
    /// <param name="lowered">Whether to enable lowering.</param>
    /// <returns>Result count.</returns>
    private async Task<int> RunAsync(bool lowered)
    {
        SqlVectorization.Enabled = lowered;
        try
        {
            var count = 0;
            await foreach (var row in _database.Current.QuerySql(Query, CancellationToken.None))
            {
                _ = row;
                count++;
            }

            return count;
        }
        finally
        {
            SqlVectorization.Enabled = true;
        }
    }
}
