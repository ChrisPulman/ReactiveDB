// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL top-order queries with vector lowering disabled and enabled.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL top-order queries")]
public class SqlVectorizedTopOrderBenchmarks
{
    /// <summary>Distinct integer ordering with a limit.</summary>
    private const string UniqueLimit = "SELECT id, k FROM t ORDER BY id LIMIT 100";

    /// <summary>Nullable integer ordering with an offset and a limit.</summary>
    private const string NullableOffset = "SELECT id, k FROM t ORDER BY k NULLS FIRST LIMIT 100 OFFSET 2000";

    /// <summary>Nullable integer ordering including all peers at the fetch boundary.</summary>
    private const string NullableTies = "SELECT id, k FROM t ORDER BY k NULLS LAST OFFSET 200 ROWS FETCH NEXT 100 ROWS WITH TIES";

    /// <summary>Descending integer ordering including all peers after an offset.</summary>
    private const string DescendingTies = "SELECT id, k FROM t ORDER BY k DESC NULLS FIRST OFFSET 200 ROWS FETCH NEXT 100 ROWS WITH TIES";

    /// <summary>Database containing the generated input.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the query shape.</summary>
    [Params(UniqueLimit, NullableOffset, NullableTies, DescendingTies)]
    public string Query { get; set; } = UniqueLimit;

    /// <summary>Creates deterministic integers with duplicate and null sort keys.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE (i * 37) % 101 END FROM range(65536) r(i)",
            CancellationToken.None);
    }

    /// <summary>Runs the query with vector lowering disabled.</summary>
    /// <returns>Number of rows consumed.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false);

    /// <summary>Runs the query with vector lowering enabled.</summary>
    /// <returns>Number of rows consumed.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true);

    /// <summary>Consumes the result on the selected query path.</summary>
    /// <param name="lowered">Whether vector lowering is enabled.</param>
    /// <returns>Number of rows consumed.</returns>
    private async Task<int> RunAsync(bool lowered)
    {
        SqlVectorization.Enabled = lowered;
        try
        {
            return await _database.Current.QuerySql(Query, CancellationToken.None).CountAsync();
        }
        finally
        {
            SqlVectorization.Enabled = true;
        }
    }
}
