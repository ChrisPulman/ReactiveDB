// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Avro codec reads and writes for 1024 telemetry records.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro telemetry codec={Codec}")]
public class AvroCodecBenchmarks
{
    /// <summary>The number of sensor readings exported.</summary>
    private const int ReadingCount = 1024;

    /// <summary>The sensor reading record schema.</summary>
    private const string Schema = """
        {"type":"record","name":"SensorReading","fields":[{"name":"sensor","type":"string"},{"name":"timestamp","type":"long"},{"name":"temperature","type":"double"},{"name":"active","type":"boolean"}]}
        """;

    /// <summary>The reusable input readings.</summary>
    private readonly IReadOnlyDictionary<string, object?>[] _readings = CreateReadings();

    /// <summary>Encoded fixture used for read measurements.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the container compression codec.</summary>
    [Params(AvroCodec.None, AvroCodec.Deflate, AvroCodec.Snappy, AvroCodec.Zstandard)]
    public AvroCodec Codec { get; set; }

    /// <summary>Verifies every exported field before measurement.</summary>
    /// <returns>The asynchronous verification operation.</returns>
    /// <exception cref="InvalidDataException">The exported readings do not round trip.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Readings(), Codec, CancellationToken.None).ConfigureAwait(false);
        _encoded = stream.ToArray();
        stream.Position = 0;
        var index = 0;
        await foreach (var record in AvroFile.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false))
        {
            if (index >= _readings.Length)
            {
                throw new InvalidDataException("Unexpected additional sensor reading.");
            }

            foreach (var field in _readings[index])
            {
                if (!record.TryGetValue(field.Key, out var actual) || !Equals(field.Value, actual))
                {
                    throw new InvalidDataException("Sensor reading did not round trip.");
                }
            }

            index++;
        }

        if (index != _readings.Length)
        {
            throw new InvalidDataException("Sensor reading count did not round trip.");
        }
    }

    /// <summary>Exports all sensor readings to an in-memory container.</summary>
    /// <returns>The encoded container length.</returns>
    [Benchmark]
    public async Task<long> Export()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Readings(), Codec, CancellationToken.None).ConfigureAwait(false);
        return stream.Length;
    }

    /// <summary>Reads and materializes the encoded telemetry fixture.</summary>
    /// <returns>The decoded telemetry records.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Import()
    {
        await using var stream = new MemoryStream(_encoded, writable: false);
        return await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Creates deterministic sensor readings.</summary>
    /// <returns>The input records.</returns>
    private static IReadOnlyDictionary<string, object?>[] CreateReadings()
    {
        const int sensorCount = 16;
        const long epoch = 1_700_000_000L;
        const double baseline = 20.0;
        const int period = 100;
        const double increment = 0.125;
        const int interval = 8;
        var records = new IReadOnlyDictionary<string, object?>[ReadingCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["sensor"] = $"sensor-{index % sensorCount}",
                ["timestamp"] = epoch + index,
                ["temperature"] = baseline + ((index % period) * increment),
                ["active"] = index % interval != 0,
            };
        }

        return records;
    }

    /// <summary>Enumerates the reusable sensor input.</summary>
    /// <returns>The sensor readings.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Readings()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var reading in _readings)
        {
            yield return reading;
        }
    }
}
