// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares physical and logical decoding of the same Avro sensor container.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro logical sensor decoding")]
public class AvroLogicalBenchmarks
{
    /// <summary>Number of sensor records in the compact fixture.</summary>
    private const int RecordCount = 128;

    /// <summary>Unix timestamp in milliseconds for the fixture.</summary>
    private const long Timestamp = 1_700_000_000_000;

    /// <summary>Unix day count for the fixture.</summary>
    private const int Day = 20_000;

    /// <summary>Stable sensor identifier encoded as a canonical UUID string.</summary>
    private const string Sensor = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>Sensor schema with date, timestamp and UUID annotations.</summary>
    private const string Schema = """
        {"type":"record","name":"Sensor","fields":[
        {"name":"timestamp","type":{"type":"long","logicalType":"timestamp-millis"}},
        {"name":"date","type":{"type":"int","logicalType":"date"}},
        {"name":"sensor","type":{"type":"string","logicalType":"uuid"}}]}
        """;

    /// <summary>Encoded container shared by both read measurements.</summary>
    private byte[] _encoded = [];

    /// <summary>Enumerates physical values for independent fixture encoding.</summary>
    /// <returns>Repeated physical sensor records.</returns>
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RecordCount; index++)
        {
            yield return new Dictionary<string, object?> { ["timestamp"] = Timestamp, ["date"] = Day, ["sensor"] = Sensor };
        }
    }

    /// <summary>Encodes once with physical APIs and verifies logical CLR values before measurement.</summary>
    /// <returns>Fixture preparation completion.</returns>
    /// <exception cref="InvalidOperationException">Logical decoding returns unexpected sensor values.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(), AvroCodec.None, CancellationToken.None);
        _encoded = stream.ToArray();
        var rows = await Logical();
        if (rows.Length != RecordCount)
        {
            throw new InvalidOperationException("Unexpected Avro sensor record count.");
        }

        foreach (var row in rows)
        {
            if (!Equals(row["timestamp"], DateTimeOffset.FromUnixTimeMilliseconds(Timestamp).UtcDateTime)
                || !Equals(row["date"], DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(Day))
                || !Equals(row["sensor"], Guid.Parse(Sensor)))
            {
                throw new InvalidOperationException("Unexpected logical Avro sensor values.");
            }
        }
    }

    /// <summary>Materializes physical long, int and string fields.</summary>
    /// <returns>Decoded physical records.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IReadOnlyDictionary<string, object?>[]> Physical()
    {
        await using var stream = new MemoryStream(_encoded, writable: false);
        return await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Materializes typed timestamp, date and UUID fields from the same bytes.</summary>
    /// <returns>Decoded logical records.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Logical()
    {
        await using var stream = new MemoryStream(_encoded, writable: false);
        return await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync();
    }
}
