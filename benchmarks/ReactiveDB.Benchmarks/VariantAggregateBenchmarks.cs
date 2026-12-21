// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures grouped VARIANT aggregates over telemetry readings.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Grouped VARIANT telemetry aggregates")]
public class VariantAggregateBenchmarks
{
    /// <summary>Number of telemetry readings.</summary>
    private const int SampleCount = 1024;

    /// <summary>Number of devices in the fixture.</summary>
    private const int GroupCount = 8;

    /// <summary>Query collecting readings per device.</summary>
    private const string ArrayQuery = "SELECT device, VARIANT_GROUP_ARRAY(reading) AS result FROM telemetry GROUP BY device";

    /// <summary>Query collecting readings by sample key per device.</summary>
    private const string ObjectQuery = "SELECT device, VARIANT_GROUP_OBJECT(sample_key, reading) AS result FROM telemetry GROUP BY device";

    /// <summary>Database containing the fixture.</summary>
    private Database _database = null!;

    /// <summary>Creates the fixture and verifies the contents of both aggregate results.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The aggregate results do not match the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (device INTEGER, sample_key VARCHAR, reading INTEGER)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO telemetry SELECT i % 8, CAST(i AS VARCHAR), i FROM range(1024) t(i)", CancellationToken.None);
        Validate(await ArrayAsync(), false);
        Validate(await ObjectAsync(), true);
    }

    /// <summary>Collects readings into an array for each device.</summary>
    /// <returns>Materialized aggregate rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ArrayAsync() =>
        _database.Current.QuerySql(ArrayQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Collects keyed readings into an object for each device.</summary>
    /// <returns>Materialized aggregate rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ObjectAsync() =>
        _database.Current.QuerySql(ObjectQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Checks every device and sample in a materialized result.</summary>
    /// <param name="rows">Aggregate rows.</param>
    /// <param name="isObject">Whether the aggregate is an object.</param>
    /// <exception cref="InvalidOperationException">The result differs from the fixture.</exception>
    private static void Validate(IReadOnlyDictionary<string, object?>[] rows, bool isObject)
    {
        var seen = new bool[SampleCount];
        var devices = new bool[GroupCount];
        if (rows.Length != GroupCount)
        {
            throw new InvalidOperationException("Unexpected telemetry group count.");
        }

        foreach (var row in rows)
        {
            var device = Convert.ToInt32(row["device"], CultureInfo.InvariantCulture);
            if (device is < 0 or >= GroupCount || devices[device] || row["result"] is not Variant result)
            {
                throw new InvalidOperationException("Unexpected telemetry group.");
            }

            devices[device] = true;
            if (isObject)
            {
                ValidateObject(result, device, seen);
            }
            else
            {
                ValidateArray(result, device, seen);
            }
        }

        foreach (var sample in seen)
        {
            if (!sample)
            {
                throw new InvalidOperationException("A telemetry sample is missing.");
            }
        }
    }

    /// <summary>Checks the object shape and each keyed reading.</summary>
    /// <param name="result">Aggregate value.</param>
    /// <param name="device">Device identifier.</param>
    /// <param name="seen">Samples already encountered.</param>
    /// <exception cref="InvalidOperationException">The shape or a sample is invalid.</exception>
    private static void ValidateObject(Variant result, int device, bool[] seen)
    {
        if (result.Value is not IReadOnlyDictionary<string, object?> fields || fields.Count != SampleCount / GroupCount)
        {
            throw new InvalidOperationException("Unexpected telemetry aggregate shape.");
        }

        foreach (var field in fields)
        {
            var value = Convert.ToInt32(field.Value ?? throw new InvalidOperationException("Unexpected null telemetry sample."), CultureInfo.InvariantCulture);
            if (!string.Equals(field.Key, value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Unexpected telemetry sample key.");
            }

            CheckSample(value, device, seen);
        }
    }

    /// <summary>Checks the array shape and each reading.</summary>
    /// <param name="result">Aggregate value.</param>
    /// <param name="device">Device identifier.</param>
    /// <param name="seen">Samples already encountered.</param>
    /// <exception cref="InvalidOperationException">The shape or a sample is invalid.</exception>
    private static void ValidateArray(Variant result, int device, bool[] seen)
    {
        if (result.Value is not IReadOnlyList<object?> values || values.Count != SampleCount / GroupCount)
        {
            throw new InvalidOperationException("Unexpected telemetry aggregate shape.");
        }

        foreach (var value in values)
        {
            CheckSample(Convert.ToInt32(value ?? throw new InvalidOperationException("Unexpected null telemetry sample."), CultureInfo.InvariantCulture), device, seen);
        }
    }

    /// <summary>Checks a sample belongs to its device and appears once.</summary>
    /// <param name="sample">Sample value.</param>
    /// <param name="device">Device identifier.</param>
    /// <param name="seen">Samples already encountered.</param>
    /// <exception cref="InvalidOperationException">The sample is invalid or duplicated.</exception>
    private static void CheckSample(int sample, int device, bool[] seen)
    {
        if (sample is < 0 or >= SampleCount || sample % GroupCount != device || seen[sample])
        {
            throw new InvalidOperationException("Unexpected telemetry sample.");
        }

        seen[sample] = true;
    }
}
