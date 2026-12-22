// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares execution paths for a filtered narrow-integer telemetry reduction.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQL narrow integer telemetry")]
public class SqlVectorizedSmallIntegerBenchmarks
{
    /// <summary>Reduces telemetry from selected devices and temperatures.</summary>
    private const string Query = "SELECT COUNT(*) AS samples, SUM(humidity) AS humidity_total, SUM(temperature) AS temperature_total "
        + "FROM telemetry WHERE device < 8 AND temperature >= 0";

    /// <summary>Database shared by the compared paths.</summary>
    private Database _database = null!;

    /// <summary>Creates deterministic telemetry and validates all execution paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A result or execution plan differs from the expected workload.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int Samples = 16_384;
        const int Humidity = 712_704;
        const int Temperature = 188_416;
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (device UINTEGER, humidity USMALLINT, temperature TINYINT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO telemetry SELECT i % 16, i % 64, i % 64 - 32 FROM range(65536) r(i)", CancellationToken.None);

        foreach (var (enabled, mode) in new[] { (false, VectorExecution.Vector), (true, VectorExecution.Scalar), (true, VectorExecution.Vector) })
        {
            var rows = await ReadAsync(Query, enabled, mode);
            if (rows.Length != 1 || Number(rows[0]["samples"]) != Samples
                || Number(rows[0]["humidity_total"]) != Humidity || Number(rows[0]["temperature_total"]) != Temperature)
            {
                throw new InvalidOperationException("Unexpected narrow integer telemetry aggregates.");
            }

            var explain = await ReadAsync($"EXPLAIN ANALYZE {Query}", enabled, mode);
            var plan = ExplainValue(explain, "vectorized");
            var batches = ExplainValue(explain, "vectorized_batches");
            var hasBatches = long.TryParse(batches, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0;
            if (plan != (enabled ? "scan, filter, aggregate" : "none") || (enabled ? !hasBatches : batches is not null))
            {
                throw new InvalidOperationException($"Unexpected telemetry execution plan '{plan}' and batch count '{batches}'.");
            }
        }
    }

    /// <summary>Runs the row engine.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false, VectorExecution.Vector);

    /// <summary>Runs the lowered batch operators in scalar mode.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ScalarBatch() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Runs the lowered batch operators with automatic optimized dispatch.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> Auto() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Converts an aggregate to an integer for fixture validation.</summary>
    /// <param name="value">Aggregate result.</param>
    /// <returns>Integer value.</returns>
    /// <exception cref="InvalidOperationException">The result is null.</exception>
    private static long Number(object? value) => value switch
    {
        null => throw new InvalidOperationException("Unexpected null aggregate."),
        Int128 wide => checked((long)wide),
        _ => Convert.ToInt64(value, CultureInfo.InvariantCulture),
    };

    /// <summary>Retrieves one explain field.</summary>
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

    /// <summary>Consumes one result using the chosen execution path.</summary>
    /// <param name="enabled">Whether lowering is enabled.</param>
    /// <param name="mode">Batch execution mode.</param>
    /// <returns>Number of result rows.</returns>
    private async Task<int> RunAsync(bool enabled, VectorExecution mode) => (await ReadAsync(Query, enabled, mode)).Length;

    /// <summary>Runs a query while restoring the flow-local settings.</summary>
    /// <param name="sql">Query or explain statement.</param>
    /// <param name="enabled">Whether lowering is enabled.</param>
    /// <param name="mode">Batch execution mode.</param>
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
