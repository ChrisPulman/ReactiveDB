// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row and vector execution for telemetry membership and range predicates.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQL membership and range filters")]
public class SqlVectorizedMembershipBenchmarks
{
    /// <summary>Number of generated input readings.</summary>
    private const int RowCount = 4096;

    /// <summary>Device ID period.</summary>
    private const int DevicePeriod = 16;

    /// <summary>Reading value period.</summary>
    private const int ReadingPeriod = 100;

    /// <summary>Interval between null device IDs.</summary>
    private const int NullDevicePeriod = 13;

    /// <summary>Interval between null readings.</summary>
    private const int NullReadingPeriod = 11;

    /// <summary>Inclusive lower range boundary.</summary>
    private const int Lower = 20;

    /// <summary>Inclusive upper range boundary.</summary>
    private const int Upper = 80;

    /// <summary>Membership and negated-range filter over the same telemetry.</summary>
    private const string Query = "SELECT id, device, reading FROM telemetry WHERE device IN (1, 3, 5, 7) AND reading NOT BETWEEN 20 AND 80";

    /// <summary>Selected device IDs for independent fixture validation.</summary>
    private static readonly bool[] Devices = [false, true, false, true, false, true, false, true, false, false, false, false, false, false, false, false];

    /// <summary>Database holding the shared telemetry.</summary>
    private Database _database = null!;

    /// <summary>Creates the fixture, checks the results and requires the intended execution plans.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A result or execution plan differs.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (id INTEGER, device INTEGER, reading INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO telemetry SELECT i, CASE WHEN i % 13 = 0 THEN NULL ELSE i % 16 END, "
            + "CASE WHEN i % 11 = 0 THEN NULL ELSE i % 100 END FROM range(4096) t(i)", CancellationToken.None);
        Verify(await ReadAsync(Query, false));
        Verify(await ReadAsync(Query, true));
        await CheckDispatchAsync(false);
        await CheckDispatchAsync(true);
    }

    /// <summary>Measures the scalar row path.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false);

    /// <summary>Measures the vector-enabled path.</summary>
    /// <returns>Number of materialized rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true);

    /// <summary>Checks every expected row in source order.</summary>
    /// <param name="rows">Materialized output.</param>
    /// <exception cref="InvalidOperationException">A result differs from the fixture.</exception>
    private static void Verify(IReadOnlyDictionary<string, object?>[] rows)
    {
        var position = 0;
        for (var id = 0; id < RowCount; id++)
        {
            if (!Matches(id))
            {
                continue;
            }

            if (position >= rows.Length || !MatchesRow(rows[position], id))
            {
                throw new InvalidOperationException("Unexpected telemetry membership result.");
            }

            position++;
        }

        if (position != rows.Length || position == 0)
        {
            throw new InvalidOperationException("Unexpected telemetry membership row count.");
        }
    }

    /// <summary>Evaluates the fixture predicate independently of SQL.</summary>
    /// <param name="id">Source row identifier.</param>
    /// <returns>Whether the row should be selected.</returns>
    private static bool Matches(int id) =>
        id % NullDevicePeriod != 0 && id % NullReadingPeriod != 0 && Devices[id % DevicePeriod]
        && id % ReadingPeriod is < Lower or > Upper;

    /// <summary>Checks all selected scalar fields.</summary>
    /// <param name="row">Result row.</param>
    /// <param name="id">Expected source identifier.</param>
    /// <returns>Whether values match.</returns>
    private static bool MatchesRow(IReadOnlyDictionary<string, object?> row, int id) =>
        Convert.ToInt32(row["id"], CultureInfo.InvariantCulture) == id
        && Convert.ToInt32(row["device"], CultureInfo.InvariantCulture) == id % DevicePeriod
        && row["reading"] is { } reading && Convert.ToInt32(reading, CultureInfo.InvariantCulture) == id % ReadingPeriod;

    /// <summary>Finds one explain output field.</summary>
    /// <param name="rows">Explain output.</param>
    /// <param name="key">Field key.</param>
    /// <returns>Field value, if present.</returns>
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

    /// <summary>Consumes the selected execution path.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Number of output rows.</returns>
    private async Task<int> RunAsync(bool enabled) => (await ReadAsync(Query, enabled)).Length;

    /// <summary>Materializes one query and restores flow-local execution settings.</summary>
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

    /// <summary>Checks the selected plan and evidence of vector batches.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">The plan or batch count is unexpected.</exception>
    private async Task CheckDispatchAsync(bool enabled)
    {
        var rows = await ReadAsync($"EXPLAIN ANALYZE {Query}", enabled);
        var plan = ExplainValue(rows, "vectorized");
        var batches = ExplainValue(rows, "vectorized_batches");
        var hasBatches = long.TryParse(batches, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0;
        if (plan != (enabled ? "scan, filter, projection" : "none") || (enabled ? !hasBatches : batches is not null))
        {
            throw new InvalidOperationException("Unexpected telemetry membership execution plan.");
        }
    }
}
