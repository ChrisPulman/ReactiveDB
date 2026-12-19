// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the row engine with SQL table aggregates lowered onto the vector kernels.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL vectorized aggregates")]
public class SqlVectorizedBenchmarks
{
    /// <summary>Global aggregate shape.</summary>
    private const string Global = "SELECT COUNT(*) AS c, SUM(b) AS s, MIN(a) AS lo, MAX(a) AS hi FROM t";

    /// <summary>Filtered aggregate shape.</summary>
    private const string Filtered = "SELECT COUNT(*) AS c, SUM(b) AS s FROM t WHERE a > 10 AND b < 50000";

    /// <summary>Grouped aggregate shape.</summary>
    private const string Grouped = "SELECT k, COUNT(*) AS c, SUM(a) AS s FROM t WHERE a <> 0 GROUP BY k";

    /// <summary>DOUBLE sum in decimal.</summary>
    private const string Double = "SELECT SUM(d) AS s, AVG(d) AS v FROM t";

    /// <summary>DOUBLE extrema with SQL decimal ties.</summary>
    private const string DoubleExtrema = "SELECT COUNT(d) AS c, MIN(d) AS lo, MAX(d) AS hi FROM t";

    /// <summary>Database holding the table.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the number of table rows.</summary>
    [Params(65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the query shape.</summary>
    [Params(Global, Filtered, Grouped, Double, DoubleExtrema)]
    public string Query { get; set; } = Global;

    /// <summary>Creates the table.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE, k INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 101 END, i, i / 8.0, i % 16 FROM range({Rows}) r(i)",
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
