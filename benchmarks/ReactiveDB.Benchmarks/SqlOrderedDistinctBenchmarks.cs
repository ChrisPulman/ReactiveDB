// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ordered distinct device readings across SQL execution paths.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQL ordered distinct readings")]
public class SqlOrderedDistinctBenchmarks
{
    /// <summary>Number of input readings.</summary>
    private const int RowCount = 8192;

    /// <summary>Number of devices repeated across the input.</summary>
    private const int DeviceCount = 128;

    /// <summary>Number of devices returned by the limited query.</summary>
    private const int PageSize = 16;

    /// <summary>Returns the latest reading for each device in device order.</summary>
    private const string FullQuery = "SELECT DISTINCT ON (device) device, reading FROM readings ORDER BY device, reading DESC";

    /// <summary>Returns the first page of latest readings.</summary>
    private const string LimitedQuery = $"{FullQuery} LIMIT 16";

    /// <summary>Database containing the generated readings.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets a value indicating whether the result is limited.</summary>
    [Params(false, true)]
    public bool Limited { get; set; }

    /// <summary>Gets the selected SQL query.</summary>
    private string Query => Limited ? LimitedQuery : FullQuery;

    /// <summary>Creates the fixture and verifies results and execution plans.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A result or execution plan is unexpected.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE readings (device INTEGER, reading INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO readings SELECT i % {DeviceCount}, i FROM range({RowCount}) r(i)",
            CancellationToken.None);

        foreach (var (enabled, mode) in new[] { (false, VectorExecution.Scalar), (true, VectorExecution.Scalar), (true, VectorExecution.Vector) })
        {
            Verify(await ReadAsync(Query, enabled, mode));
            var explain = await ReadAsync($"EXPLAIN ANALYZE {Query}", enabled, mode);
            var plan = ExplainValue(explain, "vectorized");
            var batches = ExplainValue(explain, "vectorized_batches");
            var expectedPlan = Limited ? "scan, distinct, top n, projection" : "scan, distinct, sort, projection";
            var hasBatches = long.TryParse(batches, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0;
            if (plan != (enabled ? expectedPlan : "none") || (enabled ? !hasBatches : batches is not null))
            {
                throw new InvalidOperationException($"Unexpected ordered distinct plan '{plan}' and batch count '{batches}'.");
            }
        }
    }

    /// <summary>Measures the scalar row engine.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false, VectorExecution.Scalar);

    /// <summary>Measures batch execution with scalar kernels.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ScalarBatch() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Measures batch execution with vector kernels.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> VectorBatch() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Finds an explain output value.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="key">Field name.</param>
    /// <returns>The field value, if present.</returns>
    private static string? ExplainValue(IReadOnlyDictionary<string, object?>[] rows, string key)
    {
        foreach (var row in rows)
        {
            if (Equals(row["explain_key"], key))
            {
                return row["explain_value"] as string;
            }
        }

        return null;
    }

    /// <summary>Checks each device and its independently calculated latest reading.</summary>
    /// <param name="rows">Materialized query results.</param>
    /// <exception cref="InvalidOperationException">A result is missing or incorrect.</exception>
    private void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        var expectedCount = Limited ? PageSize : DeviceCount;
        if (rows.Length != expectedCount)
        {
            throw new InvalidOperationException("Unexpected ordered distinct row count.");
        }

        for (var device = 0; device < expectedCount; device++)
        {
            if (Convert.ToInt32(rows[device]["device"], CultureInfo.InvariantCulture) != device
                || Convert.ToInt32(rows[device]["reading"], CultureInfo.InvariantCulture) != RowCount - DeviceCount + device)
            {
                throw new InvalidOperationException("Unexpected latest device reading.");
            }
        }
    }

    /// <summary>Runs the selected query and consumes all output.</summary>
    /// <param name="enabled">Whether batch lowering is enabled.</param>
    /// <param name="mode">Kernel execution mode.</param>
    /// <returns>Number of materialized rows.</returns>
    private async Task<int> RunAsync(bool enabled, VectorExecution mode) => (await ReadAsync(Query, enabled, mode)).Length;

    /// <summary>Materializes SQL results while restoring flow-local execution settings.</summary>
    /// <param name="sql">Query or explain statement.</param>
    /// <param name="enabled">Whether batch lowering is enabled.</param>
    /// <param name="mode">Kernel execution mode.</param>
    /// <returns>Materialized rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(string sql, bool enabled, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = mode;
        try
        {
            return await _database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
