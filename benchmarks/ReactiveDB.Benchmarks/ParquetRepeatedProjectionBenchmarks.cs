// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures allocations when projecting telemetry through repeated structs.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}")]
public class ParquetRepeatedProjectionBenchmarks
{
    /// <summary>Fixture name for telemetry.</summary>
    private const string TelemetryName = "telemetry";

    /// <summary>Fixture name for samples.</summary>
    private const string SamplesName = "samples";

    /// <summary>Projected identifier.</summary>
    private const int TelemetryId = 17;

    /// <summary>Repeated elements per row.</summary>
    private const int SamplesPerRow = 8;

    /// <summary>Unselected text length.</summary>
    private const int PayloadLength = 4096;

    /// <summary>Requested column alias.</summary>
    private readonly Dictionary<string, int> _projection = new() { ["selected"] = TelemetryId };

    /// <summary>Serialized input.</summary>
    private byte[] _data = [];

    /// <summary>Gets or sets the number of telemetry rows.</summary>
    [Params(128, 4096)]
    public int RowCount { get; set; }

    /// <summary>Materializes and serializes input, then checks both consumers outside measurement.</summary>
    /// <returns>Fixture preparation completion.</returns>
    /// <exception cref="InvalidOperationException">Checksums differ.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        for (var rowIndex = 0; rowIndex < RowCount; rowIndex++)
        {
            var samples = new object?[SamplesPerRow];
            for (var sample = 0; sample < SamplesPerRow; sample++)
            {
                samples[sample] = new Dictionary<string, object?> { [TelemetryName] = rowIndex + sample, ["payload"] = new string((char)('a' + sample), PayloadLength) };
            }

            rows.Add(new Dictionary<string, object?> { [SamplesName] = samples });
        }

        ParquetField[] schema = [ParquetField.List(SamplesName, ParquetField.Struct(
            "element",
            [ParquetField.Scalar(TelemetryName, typeof(int)).WithFieldId(TelemetryId), ParquetField.Scalar("payload", typeof(string))]))];
        await using var stream = new MemoryStream();
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), schema, stream, default);
        _data = stream.ToArray();
        var full = await FullRead();
        var projected = await NarrowProjection();
        long expected = 0;
        for (var rowIndex = 0; rowIndex < RowCount; rowIndex++)
        {
            for (var sample = 0; sample < SamplesPerRow; sample++)
            {
                expected += rowIndex + sample;
            }
        }

        if (full != expected || projected != expected)
        {
            throw new InvalidOperationException("Repeated projection checksum differs from the fixture.");
        }
    }

    /// <summary>Reads complete structs including their unused string payloads.</summary>
    /// <returns>Telemetry checksum.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> FullRead()
    {
        await using var stream = new MemoryStream(_data, false);
        long checksum = 0;
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            foreach (var sample in (ImmutableArray<object?>)row[SamplesName]!)
            {
                checksum += (int)((IReadOnlyDictionary<string, object?>)sample!)[TelemetryName]!;
            }
        }

        return checksum;
    }

    /// <summary>Reads only the telemetry descendant identified through the list.</summary>
    /// <returns>Telemetry checksum.</returns>
    [Benchmark]
    public async Task<long> NarrowProjection()
    {
        await using var stream = new MemoryStream(_data, false);
        long checksum = 0;
        await foreach (var row in Parquet.ReadByFieldIdAsync(stream, _projection, default))
        {
            foreach (var value in (ImmutableArray<object?>)row["selected"]!)
            {
                checksum += (int)value!;
            }
        }

        return checksum;
    }
}
