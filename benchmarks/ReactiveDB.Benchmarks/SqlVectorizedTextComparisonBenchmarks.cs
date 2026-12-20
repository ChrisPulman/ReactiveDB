// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the row engine with SQL table aggregates lowered onto the vector kernels.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL ordinal text comparisons")]
public class SqlVectorizedTextComparisonBenchmarks
{
    /// <summary>Ordinal equality including nullable rows.</summary>
    private const string Equal = "SELECT COUNT(*) AS c FROM t WHERE label = 'alpha'";

    /// <summary>Ordinal inequality including nullable rows.</summary>
    private const string NotEqual = "SELECT COUNT(*) AS c FROM t WHERE label <> 'alpha'";

    /// <summary>Database holding the table.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the number of table rows.</summary>
    [Params(65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the query shape.</summary>
    [Params(Equal, NotEqual)]
    public string Query { get; set; } = Equal;

    /// <summary>Creates the table.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (label TEXT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL WHEN i % 3 = 0 THEN 'alpha' WHEN i % 3 = 1 THEN 'Alpha' ELSE 'beta' END FROM range({Rows}) r(i)",
            CancellationToken.None);
    }

    /// <summary>Runs the query on the row engine.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false);

    /// <summary>Runs the query lowered onto the vector kernels.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true);

    /// <summary>Runs the query on one path.</summary>
    /// <param name="lowered">Whether binding may lower the query.</param>
    /// <returns>Result rows.</returns>
    private async Task<int> RunAsync(bool lowered)
    {
        SqlVectorization.Enabled = lowered;
        var rows = await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        return rows.Length;
    }
}
