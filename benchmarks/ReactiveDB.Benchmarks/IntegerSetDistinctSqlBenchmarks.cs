// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares public SQL integer distinct queries across row and batch execution.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL integer distinctness")]
public class IntegerSetDistinctSqlBenchmarks
{
    /// <summary>The number of generated readings spanning multiple batches.</summary>
    private const int RowCount = 65_536;

    /// <summary>The number of repeated device keys before centering around zero.</summary>
    private const int DeviceCount = 257;

    /// <summary>The offset producing both negative and nonnegative devices.</summary>
    private const int DeviceOffset = 128;

    /// <summary>The number of repeated channel keys.</summary>
    private const int ChannelCount = 17;

    /// <summary>The interval between null device keys.</summary>
    private const int DeviceNullInterval = 11;

    /// <summary>The interval between null channel keys.</summary>
    private const int ChannelNullInterval = 13;

    /// <summary>The query retaining the first payload for each surviving device.</summary>
    private const string DistinctOnQuery = "SELECT DISTINCT ON (device) payload FROM readings WHERE device >= 0";

    /// <summary>The query retaining distinct nullable device and channel pairs.</summary>
    private const string DistinctPairQuery = "SELECT DISTINCT device, channel FROM readings";

    /// <summary>Groups signed device remainders alongside nullable channel keys.</summary>
    private const string CalculatedQuery = "SELECT DISTINCT device % 16 AS bucket, channel FROM readings";

    /// <summary>Most later readings fall outside this early ordered page.</summary>
    private const string EarlyPageQuery = "SELECT DISTINCT ON (device, channel) payload FROM readings ORDER BY payload ASC LIMIT 32 OFFSET 8";

    /// <summary>Each later reading can improve the latest ordered page.</summary>
    private const string LatePageQuery = "SELECT DISTINCT ON (device, channel) payload FROM readings ORDER BY payload DESC LIMIT 32 OFFSET 8";

    /// <summary>Measures a percentage of the complete distinct population after a large offset.</summary>
    private const string PercentageQuery = "SELECT DISTINCT device, channel FROM readings LIMIT 10% OFFSET 4000";

    /// <summary>The database containing repeated nullable integer readings.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the public SQL query to materialize.</summary>
    [Params(DistinctOnQuery, DistinctPairQuery, CalculatedQuery, EarlyPageQuery, LatePageQuery, PercentageQuery)]
    public string Query { get; set; } = DistinctOnQuery;

    /// <summary>Generates readings and verifies complete ordered results across execution modes.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Execution modes return empty or unequal results.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE readings (device INTEGER, channel INTEGER, payload INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO readings SELECT CASE WHEN i % {DeviceNullInterval} = 0 THEN NULL ELSE (i % {DeviceCount}) - {DeviceOffset} END, "
            + $"CASE WHEN i % {ChannelNullInterval} = 0 THEN NULL ELSE i % {ChannelCount} END, i FROM range({RowCount}) r(i)",
            CancellationToken.None);

        var expected = await ReadAsync(false, VectorExecution.Scalar);
        if (expected.Length == 0)
        {
            throw new InvalidOperationException("Integer distinct SQL benchmark returned no rows.");
        }

        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            var actual = await ReadAsync(true, mode);
            if (actual.Length != expected.Length)
            {
                throw new InvalidOperationException("Integer distinct SQL execution paths returned different row counts.");
            }

            for (var index = 0; index < expected.Length; index++)
            {
                ValidateRow(expected[index], actual[index]);
            }
        }
    }

    /// <summary>Measures scalar row execution and complete SQL result materialization.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> RowEngine() => (await ReadAsync(false, VectorExecution.Scalar)).Length;

    /// <summary>Measures enabled batch SQL execution with scalar kernels.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> LoweredScalar() => (await ReadAsync(true, VectorExecution.Scalar)).Length;

    /// <summary>Measures enabled batch SQL execution with vector kernels.</summary>
    /// <returns>The number of materialized rows.</returns>
    [Benchmark]
    public async Task<int> LoweredVector() => (await ReadAsync(true, VectorExecution.Vector)).Length;

    /// <summary>Verifies that one result row contains the expected columns and values.</summary>
    /// <param name="expected">The scalar row result.</param>
    /// <param name="actual">The corresponding batch result.</param>
    /// <exception cref="InvalidOperationException">The rows contain unequal columns or values.</exception>
    private static void ValidateRow(IReadOnlyDictionary<string, object?> expected, IReadOnlyDictionary<string, object?> actual)
    {
        if (actual.Count != expected.Count)
        {
            throw new InvalidOperationException("Integer distinct SQL execution paths returned different column counts.");
        }

        foreach (var column in expected)
        {
            if (!actual.TryGetValue(column.Key, out var value) || !Equals(column.Value, value))
            {
                throw new InvalidOperationException("Integer distinct SQL execution paths returned different ordered values.");
            }
        }
    }

    /// <summary>Materializes SQL results while restoring flow-local execution settings.</summary>
    /// <param name="enabled">Whether SQL batch lowering is enabled.</param>
    /// <param name="mode">The kernel execution mode.</param>
    /// <returns>The complete ordered SQL result.</returns>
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
