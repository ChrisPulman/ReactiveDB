// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the row engine with SQL table aggregates lowered onto the vector kernels.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL grouped DOUBLE and distinct aggregates")]
public class SqlVectorizedNullableAggregateBenchmarks
{
    /// <summary>Nullable grouped floating-point reductions.</summary>
    private const string GroupedDouble = "SELECT k, COUNT(d) AS c, SUM(d) AS s, AVG(d) AS v, MIN(d) AS lo, MAX(d) AS hi FROM t GROUP BY k";

    /// <summary>Global distinct count of nullable integral values.</summary>
    private const string Distinct = "SELECT COUNT(DISTINCT a) AS c FROM t";

    /// <summary>Grouped distinct count of nullable integral values.</summary>
    private const string GroupedDistinct = "SELECT k, COUNT(DISTINCT a) AS c FROM t GROUP BY k";

    /// <summary>Database holding the table.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the number of table rows.</summary>
    [Params(65_536)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the query shape.</summary>
    [Params(GroupedDouble, Distinct, GroupedDistinct)]
    public string Query { get; set; } = GroupedDouble;

    /// <summary>Creates the table.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE, k INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 101 END, i, CASE WHEN i % 13 = 0 THEN NULL ELSE i / 8.0 END, i % 16 FROM range({Rows}) r(i)",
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
