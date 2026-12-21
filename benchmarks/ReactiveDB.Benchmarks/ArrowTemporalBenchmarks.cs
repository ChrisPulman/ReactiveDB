// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures mixed temporal IPC encoding and decoding allocations.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow temporal rows = {Rows}")]
[MemoryDiagnoser]
public class ArrowTemporalBenchmarks
{
    /// <summary>Schema shared by the fixture and writer measurement.</summary>
    private static readonly Dictionary<string, Type> Columns = new()
    {
        ["date"] = typeof(DateOnly),
        ["time"] = typeof(TimeOnly),
        ["timestamp"] = typeof(DateTime),
        ["zoned"] = typeof(DateTimeOffset),
        ["duration"] = typeof(TimeSpan),
    };

    /// <summary>Rows reused by the writer measurement.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>Encoded input reused by the reader measurements.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the number of rows in the input.</summary>
    [Params(128, 4097)]
    public int Rows { get; set; }

    /// <summary>Creates deterministic mixed temporal values and verifies the round trip.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The decoded values differ from the fixture.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const int nullStride = 7;
        const int midpoint = 2048;
        var epoch = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            var missing = index % nullStride == 0;
            var timestamp = epoch.AddTicks(index * TimeSpan.TicksPerMicrosecond);
            _rows[index] = new Dictionary<string, object?>
            {
                ["date"] = missing ? null : DateOnly.FromDateTime(epoch.AddDays(index)),
                ["time"] = missing ? null : new TimeOnly(index * TimeSpan.TicksPerSecond),
                ["timestamp"] = missing ? null : timestamp,
                ["zoned"] = missing ? null : new DateTimeOffset(timestamp, TimeSpan.Zero),
                ["duration"] = missing ? null : TimeSpan.FromTicks((index - midpoint) * TimeSpan.TicksPerMicrosecond),
            };
        }

        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        _encoded = stream.ToArray();
        stream.Position = 0;
        await VerifyAsync(stream);
    }

    /// <summary>Measures decoding and row dictionary materialization.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> ReadRows()
    {
        await using var stream = new MemoryStream(_encoded, false);
        return await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).CountAsync();
    }

    /// <summary>Measures decoding into managed batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> ReadBatches()
    {
        await using var stream = new MemoryStream(_encoded, false);
        var count = 0;
        await foreach (var batch in ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None))
        {
            count += batch.Length;
        }

        return count;
    }

    /// <summary>Measures temporal encoding, framing and batching.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteRows()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Checks each decoded field before measuring the codec.</summary>
    /// <param name="stream">Encoded input.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">Decoded rows differ.</exception>
    private async Task VerifyAsync(Stream stream)
    {
        var rowIndex = 0;
        await foreach (var row in ArrowIpc.ReadStreamAsync(stream, CancellationToken.None))
        {
            foreach (var key in Columns.Keys)
            {
                if (!Equals(_rows[rowIndex][key], row[key]))
                {
                    throw new InvalidOperationException("Temporal IPC round trip returned unexpected values.");
                }
            }

            rowIndex++;
        }

        if (rowIndex != Rows)
        {
            throw new InvalidOperationException("Temporal IPC round trip returned an unexpected row count.");
        }
    }
}
