// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row and vector execution for independently filtered telemetry aggregates.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQL aggregate filters")]
public class SqlVectorizedAggregateFilterBenchmarks
{
    /// <summary>Expected count for device IDs below four.</summary>
    private const long ExpectedCount = 1024;

    /// <summary>Expected sum for device IDs at least eight.</summary>
    private const long ExpectedSum = 7168;

    /// <summary>Expected mean for non-null readings on device IDs below eight.</summary>
    private const double ExpectedAverage = 4;

    /// <summary>Tolerance for the floating-point mean.</summary>
    private const double Tolerance = 0.000000001;

    /// <summary>Independent filters on count, sum and average.</summary>
    private const string Query = "SELECT COUNT(*) FILTER (WHERE device < 4) AS samples, "
        + "SUM(reading) FILTER (WHERE device >= 8) AS total, AVG(reading) FILTER (WHERE device < 8) AS average FROM telemetry";

    /// <summary>Database shared by both paths.</summary>
    private Database _database = null!;

    /// <summary>Creates the fixture and validates results and execution plans.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A result or execution plan differs.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (device INTEGER, reading INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO telemetry SELECT i % 16, CASE WHEN i % 16 = 0 THEN NULL ELSE i % 8 END FROM range(4096) t(i)",
            CancellationToken.None);
        Verify(await ReadAsync(Query, false));
        Verify(await ReadAsync(Query, true));
        await CheckDispatchAsync(false);
        await CheckDispatchAsync(true);
    }

    /// <summary>Measures scalar row aggregation.</summary>
    /// <returns>Materialized aggregate row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false);

    /// <summary>Measures vector-enabled aggregation.</summary>
    /// <returns>Materialized aggregate row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true);

    /// <summary>Checks each independently calculated fixture aggregate.</summary>
    /// <param name="rows">Materialized query result.</param>
    /// <exception cref="InvalidOperationException">The result differs from the fixture.</exception>
    private static void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        if (rows.Length != 1)
        {
            throw new InvalidOperationException("Unexpected filtered aggregate row count.");
        }

        var row = rows[0];
        if (Number(row["samples"]) != ExpectedCount || Number(row["total"]) != ExpectedSum
            || row["average"] is not { } average || Math.Abs(Convert.ToDouble(average, CultureInfo.InvariantCulture) - ExpectedAverage) > Tolerance)
        {
            throw new InvalidOperationException("Unexpected filtered telemetry aggregates.");
        }
    }

    /// <summary>Converts an integral aggregate while preserving wide integer values.</summary>
    /// <param name="value">Aggregate value.</param>
    /// <returns>Integral result.</returns>
    /// <exception cref="InvalidOperationException">The aggregate is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Number(object? value) => value switch
    {
        null => throw new InvalidOperationException("Unexpected null aggregate."),
        Int128 wide => checked((long)wide),
        _ => Convert.ToInt64(value, CultureInfo.InvariantCulture),
    };

    /// <summary>Gets one explain field.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="key">Field name.</param>
    /// <returns>Field value when present.</returns>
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

    /// <summary>Consumes the chosen execution path.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Number of output rows.</returns>
    private async Task<int> RunAsync(bool enabled) => (await ReadAsync(Query, enabled)).Length;

    /// <summary>Runs a query while preserving flow-local execution settings.</summary>
    /// <param name="sql">Query or explain statement.</param>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Materialized rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(string sql, bool enabled)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = VectorExecution.Vector;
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

    /// <summary>Requires the expected plan and actual vector batch execution.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">The plan or batch count is unexpected.</exception>
    private async Task CheckDispatchAsync(bool enabled)
    {
        var rows = await ReadAsync($"EXPLAIN ANALYZE {Query}", enabled);
        var plan = ExplainValue(rows, "vectorized");
        var batches = ExplainValue(rows, "vectorized_batches");
        var hasBatches = long.TryParse(batches, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0;
        if (plan != (enabled ? "scan, aggregate filter, aggregate" : "none") || (enabled ? !hasBatches : batches is not null))
        {
            throw new InvalidOperationException("Unexpected filtered aggregate execution plan.");
        }
    }
}
