// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares stored primary and computed numeric secondary SQL sorting through row, scalar, and automatic vector execution.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL computed secondary sorting")]
public class SqlComputedSecondaryBenchmarks
{
    /// <summary>Number of generated input rows.</summary>
    private const int RowCount = 8193;

    /// <summary>Number of rows in the bounded result.</summary>
    private const int PageSize = 128;

    /// <summary>Complete ordering with nullable and duplicate keys.</summary>
    private const string FullSort = "SELECT id, k, d * 1.8 + 32 AS fahrenheit FROM t ORDER BY k ASC NULLS LAST, fahrenheit DESC NULLS FIRST, id ASC";

    /// <summary>Bounded ordering using the same keys and an offset.</summary>
    private const string BoundedSort = $"{FullSort} LIMIT 128 OFFSET 64";

    /// <summary>Fixed-point secondary ordering with adjacent readings beyond exact DOUBLE integer precision.</summary>
    private const string ExactSort = "SELECT id, k, b * 0.01 AS calibrated FROM t ORDER BY k ASC NULLS LAST, calibrated DESC NULLS FIRST, id ASC";

    /// <summary>Bounded fixed-point ordering with primary peers and an offset.</summary>
    private const string ExactPage = $"{ExactSort} LIMIT 128 OFFSET 64";

    /// <summary>Database shared by each execution path.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the sorting query.</summary>
    [Params(FullSort, BoundedSort, ExactSort, ExactPage)]
    public string Query { get; set; } = FullSort;

    /// <summary>Creates deterministic inputs and verifies complete ordered result equivalence.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The execution paths disagree.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, d DOUBLE, b BIGINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE (i * 37) % 7 END, CASE WHEN i % 17 = 0 THEN NULL ELSE (i % 31) / 8.0 END, "
            + $"CASE WHEN i % 13 = 0 THEN NULL ELSE 9007199254740992 + (i * 37) % 8191 END FROM range({RowCount}) r(i)",
            CancellationToken.None);
        var expected = await ReadAsync(false, VectorExecution.Scalar);
        if (expected.Length != (Query is FullSort or ExactSort ? RowCount : PageSize))
        {
            throw new InvalidOperationException("Unexpected sorting benchmark result count.");
        }

        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            var actual = await ReadAsync(true, mode);
            if (actual.Length != expected.Length)
            {
                throw new InvalidOperationException("Sorting execution paths returned different row counts.");
            }

            for (var index = 0; index < expected.Length; index++)
            {
                foreach (var (name, value) in expected[index])
                {
                    if (!actual[index].TryGetValue(name, out var other) || !Equals(value, other))
                    {
                        throw new InvalidOperationException("Sorting execution paths returned different ordered values.");
                    }
                }
            }
        }
    }

    /// <summary>Measures row-engine sorting and result materialization.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> RowEngine() => (await ReadAsync(false, VectorExecution.Scalar)).Length;

    /// <summary>Measures lowered sorting using scalar reference kernels.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> ScalarVector() => (await ReadAsync(true, VectorExecution.Scalar)).Length;

    /// <summary>Measures automatic vector execution and result materialization.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> AutoVector() => (await ReadAsync(true, VectorExecution.Vector)).Length;

    /// <summary>Materializes a query while preserving flow-local execution settings.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <param name="mode">Kernel implementation to select.</param>
    /// <returns>Complete ordered result rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool enabled, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = mode;
        try
        {
            return await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
