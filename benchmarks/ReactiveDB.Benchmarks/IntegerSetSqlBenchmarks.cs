// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL integer multiset operations across execution paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL integer multisets")]
public class IntegerSetSqlBenchmarks
{
    /// <summary>Input size crossing a batch boundary.</summary>
    private const int RowCount = 4097;

    /// <summary>Database holding repeated nullable integer keys.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the multiset operation to materialize.</summary>
    [Params("INTERSECT ALL", "EXCEPT ALL")]
    public string Operation { get; set; } = "INTERSECT ALL";

    /// <summary>Creates inputs and checks complete ordered results against row execution.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Execution paths return different results.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE set_left (value INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("CREATE TABLE set_right (other INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO set_left SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE (i % 97) - 48 END FROM range({RowCount}) r(i)",
            CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO set_right SELECT CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 89) - 44 END FROM range({RowCount}) r(i)",
            CancellationToken.None);

        var expected = await ReadAsync(false, VectorExecution.Scalar);
        if (expected.Length == 0)
        {
            throw new InvalidOperationException("Integer multiset benchmark returned no rows.");
        }

        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            var actual = await ReadAsync(true, mode);
            if (actual.Length != expected.Length)
            {
                throw new InvalidOperationException("Integer multiset execution paths returned different row counts.");
            }

            for (var index = 0; index < expected.Length; index++)
            {
                if (actual[index].Count != 1 || !actual[index].TryGetValue("value", out var value) || !Equals(expected[index]["value"], value))
                {
                    throw new InvalidOperationException("Integer multiset execution paths returned different ordered values.");
                }
            }
        }
    }

    /// <summary>Measures row execution and complete result materialization.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> RowEngine() => (await ReadAsync(false, VectorExecution.Scalar)).Length;

    /// <summary>Measures lowered execution with scalar kernels.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> LoweredScalar() => (await ReadAsync(true, VectorExecution.Scalar)).Length;

    /// <summary>Measures lowered execution with vector kernels.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> LoweredVector() => (await ReadAsync(true, VectorExecution.Vector)).Length;

    /// <summary>Materializes the public SQL query while restoring flow-local execution settings.</summary>
    /// <param name="enabled">Whether SQL vector lowering is enabled.</param>
    /// <param name="mode">The kernel execution mode.</param>
    /// <returns>The complete ordered result.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool enabled, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = mode;
        try
        {
            return await _database.Current.QuerySql($"SELECT value FROM set_left {Operation} SELECT other FROM set_right", CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
