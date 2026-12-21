// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares execution paths for DOUBLE grouping and distinct telemetry readings.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL DOUBLE telemetry groups")]
public class SqlVectorizedDoubleGroupBenchmarks
{
    /// <summary>Groups by a DOUBLE key.</summary>
    private const string DoubleGroup = "SELECT bucket, COUNT(*) AS samples, COUNT(DISTINCT reading) AS distinct_readings FROM telemetry GROUP BY bucket";

    /// <summary>Groups by DOUBLE and INTEGER keys.</summary>
    private const string MixedGroup = "SELECT bucket, device, COUNT(*) AS samples, COUNT(DISTINCT reading) AS distinct_readings FROM telemetry GROUP BY bucket, device";

    /// <summary>Counts distinct DOUBLE readings globally.</summary>
    private const string DoubleDistinct = "SELECT COUNT(DISTINCT reading) AS distinct_readings FROM telemetry";

    /// <summary>Number of DOUBLE buckets.</summary>
    private const int BucketCount = 32;

    /// <summary>Number of devices.</summary>
    private const int DeviceCount = 4;

    /// <summary>Number of fixture readings.</summary>
    private const int RowCount = 8192;

    /// <summary>Number of distinct reading values.</summary>
    private const int ReadingCount = 256;

    /// <summary>Scale used for the DOUBLE bucket values.</summary>
    private const int BucketScale = 8;

    /// <summary>Database shared by the compared execution paths.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the aggregation shape.</summary>
    [Params(DoubleGroup, MixedGroup, DoubleDistinct)]
    public string Query { get; set; } = DoubleGroup;

    /// <summary>Creates 8,192 readings and verifies all execution paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">An aggregate result differs from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (bucket DOUBLE, device INTEGER, reading DOUBLE)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO telemetry SELECT (i % 32) / 8.0, CASE WHEN i % 128 < 32 THEN 0 WHEN i % 128 < 64 THEN 1 "
            + "WHEN i % 128 < 96 THEN 2 ELSE 3 END, (i % 256) / 8.0 FROM range(8192) r(i)", CancellationToken.None);
        Validate(await ReadAsync(false, VectorExecution.Scalar));
        Validate(await ReadAsync(true, VectorExecution.Scalar));
        Validate(await ReadAsync(true, VectorExecution.Vector));
    }

    /// <summary>Measures scalar row execution.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ScalarRows() => ReadAsync(false, VectorExecution.Scalar);

    /// <summary>Measures lowered execution using scalar batches.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ScalarBatches() => ReadAsync(true, VectorExecution.Scalar);

    /// <summary>Measures lowered execution with automatic vector selection.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Auto() => ReadAsync(true, VectorExecution.Vector);

    /// <summary>Checks a group key and its expected aggregate counts.</summary>
    /// <param name="row">Aggregate row.</param>
    /// <param name="mixed">Whether the device key is present.</param>
    /// <param name="seen">Group keys already encountered.</param>
    /// <exception cref="InvalidOperationException">The group is invalid or duplicated.</exception>
    private static void ValidateGroup(IReadOnlyDictionary<string, object?> row, bool mixed, bool[] seen)
    {
        var index = GroupIndex(row, mixed);
        var groupsPerBucket = mixed ? DeviceCount : 1;
        if (seen[index] || Number(row, "samples") != RowCount / BucketCount / groupsPerBucket
            || Number(row, "distinct_readings") != ReadingCount / BucketCount / groupsPerBucket)
        {
            throw new InvalidOperationException("Unexpected telemetry group aggregates.");
        }

        seen[index] = true;
    }

    /// <summary>Maps a valid group key to a unique index.</summary>
    /// <param name="row">Aggregate row.</param>
    /// <param name="mixed">Whether the device key is present.</param>
    /// <returns>Group index.</returns>
    /// <exception cref="InvalidOperationException">The key is invalid.</exception>
    private static int GroupIndex(IReadOnlyDictionary<string, object?> row, bool mixed)
    {
        var bucket = Convert.ToDouble(row["bucket"] ?? throw new InvalidOperationException("Unexpected null bucket."), CultureInfo.InvariantCulture) * BucketScale;
        var device = mixed ? Number(row, "device") : 0;
        if (bucket is < 0 or >= BucketCount || !double.IsInteger(bucket) || device is < 0 or >= DeviceCount)
        {
            throw new InvalidOperationException("Unexpected telemetry group key.");
        }

        return ((int)bucket * (mixed ? DeviceCount : 1)) + (int)device;
    }

    /// <summary>Reads an integral aggregate or key.</summary>
    /// <param name="row">Result row.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Integral value.</returns>
    /// <exception cref="InvalidOperationException">The value is null.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Number(IReadOnlyDictionary<string, object?> row, string column) =>
        Convert.ToInt64(row[column] ?? throw new InvalidOperationException("Unexpected null result."), CultureInfo.InvariantCulture);

    /// <summary>Runs the query and restores flow-local execution settings.</summary>
    /// <param name="enabled">Whether lowering is enabled.</param>
    /// <param name="mode">Batch execution mode.</param>
    /// <returns>Materialized result rows.</returns>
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

    /// <summary>Checks the expected groups and counts independently of row order.</summary>
    /// <param name="rows">Materialized aggregate results.</param>
    /// <exception cref="InvalidOperationException">A result differs from the fixture.</exception>
    private void Validate(IReadOnlyDictionary<string, object?>[] rows)
    {
        if (Query == DoubleDistinct)
        {
            if (rows.Length != 1 || Number(rows[0], "distinct_readings") != ReadingCount)
            {
                throw new InvalidOperationException("Unexpected global distinct count.");
            }

            return;
        }

        var mixed = Query == MixedGroup;
        var seen = new bool[mixed ? BucketCount * DeviceCount : BucketCount];
        if (rows.Length != seen.Length)
        {
            throw new InvalidOperationException("Unexpected telemetry group count.");
        }

        foreach (var row in rows)
        {
            ValidateGroup(row, mixed, seen);
        }
    }
}
