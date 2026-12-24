// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct and reader-resolved logical decoding with identical telemetry row shapes.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Avro logical telemetry resolution")]
public class AvroLogicalResolutionBenchmarks
{
    /// <summary>Number of telemetry samples in the shared container.</summary>
    private const int RowCount = 4096;

    /// <summary>Unix timestamp in milliseconds at the start of the sample series.</summary>
    private const long StartMilliseconds = 1_700_000_000_000;

    /// <summary>Sampling interval in milliseconds.</summary>
    private const int Interval = 1000;

    /// <summary>Unix calendar day used by every telemetry sample.</summary>
    private const int Day = 20_000;

    /// <summary>Milliseconds after midnight for the sensor's acquisition time.</summary>
    private const int TimeMilliseconds = 43_200_000;

    /// <summary>Identical writer and reader schema ensuring equivalent projected fields.</summary>
    private const string Schema = """
        {"type":"record","name":"Telemetry","fields":[
        {"name":"id","type":"long"},
        {"name":"timestamp","type":{"type":"long","logicalType":"timestamp-millis"}},
        {"name":"date","type":{"type":"int","logicalType":"date"}},
        {"name":"time","type":{"type":"int","logicalType":"time-millis"}}]}
        """;

    /// <summary>Encoded physical values reused by both decoding paths.</summary>
    private byte[] _file = [];

    /// <summary>Produces physical telemetry values independently of either logical reader.</summary>
    /// <returns>Avro writer records.</returns>
    public static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var index = 0; index < RowCount; index++)
        {
            var timestamp = StartMilliseconds + ((long)index * Interval);
            yield return new Dictionary<string, object?> { ["id"] = (long)index, ["timestamp"] = timestamp, ["date"] = Day, ["time"] = TimeMilliseconds };
        }
    }

    /// <summary>Encodes telemetry once and validates both logical readers against expected CLR values.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Logical telemetry values differ.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(), AvroCodec.None, CancellationToken.None);
        _file = stream.ToArray();
        foreach (var rows in new[] { await DirectLogical(), await ResolvedLogical() })
        {
            if (rows.Length != RowCount)
            {
                throw new InvalidOperationException("Unexpected logical telemetry record count.");
            }

            var date = DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(Day);
            var time = TimeOnly.MinValue.Add(TimeSpan.FromMilliseconds(TimeMilliseconds));
            for (var index = 0; index < rows.Length; index++)
            {
                var timestamp = DateTimeOffset.FromUnixTimeMilliseconds(StartMilliseconds + ((long)index * Interval)).UtcDateTime;
                const int fieldCount = 4;
                if (rows[index].Count != fieldCount || !Equals(rows[index]["id"], (long)index)
                    || !Equals(rows[index]["timestamp"], timestamp) || !Equals(rows[index]["date"], date)
                    || !Equals(rows[index]["time"], time))
                {
                    throw new InvalidOperationException("Unexpected decoded logical telemetry sample.");
                }
            }
        }
    }

    /// <summary>Materializes logical telemetry directly using writer annotations.</summary>
    /// <returns>Decoded logical records.</returns>
    [Benchmark(Baseline = true)]
    public async Task<IReadOnlyDictionary<string, object?>[]> DirectLogical()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        return await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Materializes the same logical fields using an explicit reader schema.</summary>
    /// <returns>Decoded logical records.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> ResolvedLogical()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        return await AvroFile.ReadResolvedLogicalAsync(stream, Schema, CancellationToken.None).ToArrayAsync();
    }
}
