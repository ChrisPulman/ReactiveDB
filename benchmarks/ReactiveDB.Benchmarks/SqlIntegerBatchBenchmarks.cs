// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares integer SQL projections through row, lowered scalar, and vector execution.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL integer arithmetic")]
public class SqlIntegerBatchBenchmarks
{
    /// <summary>Number of generated input rows.</summary>
    private const int RowCount = 4096;

    /// <summary>Integer sensor arithmetic projected for every input row.</summary>
    private const string Query = "SELECT id, reading + 7 AS increased, reading - 3 AS decreased, reading * 4 AS scaled, (reading + bias) * 3 - bias AS calibrated FROM sensors";

    /// <summary>Database shared by each execution path.</summary>
    private Database _database = null!;

    /// <summary>Creates deterministic inputs and verifies complete ordered result equivalence.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The execution paths disagree.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE sensors (id INTEGER, reading INTEGER, bias INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO sensors SELECT i, (i % 101) - 50, (i % 7) - 3 FROM range({RowCount}) r(i)",
            CancellationToken.None);
        var expected = await ReadAsync(false, VectorExecution.Scalar);
        if (expected.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected integer projection benchmark result count.");
        }

        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            var actual = await ReadAsync(true, mode);
            if (actual.Length != expected.Length)
            {
                throw new InvalidOperationException("Projection execution paths returned different row counts.");
            }

            for (var index = 0; index < expected.Length; index++)
            {
                foreach (var (name, value) in expected[index])
                {
                    if (!actual[index].TryGetValue(name, out var other) || !Equals(value, other))
                    {
                        throw new InvalidOperationException("Projection execution paths returned different ordered values.");
                    }
                }
            }
        }
    }

    /// <summary>Measures row-engine integer projection and result materialization.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> RowEngine() => (await ReadAsync(false, VectorExecution.Scalar)).Length;

    /// <summary>Measures lowered integer projection using scalar reference kernels.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> LoweredScalar() => (await ReadAsync(true, VectorExecution.Scalar)).Length;

    /// <summary>Measures automatic vector execution and result materialization.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> LoweredVector() => (await ReadAsync(true, VectorExecution.Vector)).Length;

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
