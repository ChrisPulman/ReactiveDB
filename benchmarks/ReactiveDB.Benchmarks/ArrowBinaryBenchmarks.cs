// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures allocation and throughput for variable-size binary IPC columns.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow binary IPC")]
[MemoryDiagnoser]
public class ArrowBinaryBenchmarks
{
    /// <summary>Rows spanning two record batches.</summary>
    private const int RowCount = 4097;

    /// <summary>Binary column name.</summary>
    private const string Column = "bytes";

    /// <summary>Frequency of null rows.</summary>
    private const int NullFrequency = 3;

    /// <summary>Input rows reused by the writer measurement.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>First full batch for equivalent export comparisons.</summary>
    private ArrowManagedBatch _batch = null!;

    /// <summary>Encoded IPC stream reused by the reader measurement.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the payload byte count per non-null value.</summary>
    [Params(16, 1024)]
    public int PayloadBytes { get; set; }

    /// <summary>Prepares deterministic nullable binary input and its IPC stream.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var payload = new byte[PayloadBytes];
        for (var offset = 0; offset < payload.Length; offset++)
        {
            payload[offset] = unchecked((byte)offset);
        }

        _rows = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = new Dictionary<string, object?> { [Column] = index % NullFrequency == 0 ? null : payload };
        }

        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [Column] = typeof(byte[]) }, stream, CancellationToken.None);
        _encoded = stream.ToArray();
        stream.Position = 0;
        _batch = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).FirstAsync();
    }

    /// <summary>Measures owned byte-array decoding and row materialization.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> Read()
    {
        await using var stream = new MemoryStream(_encoded, false);
        return await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).CountAsync();
    }

    /// <summary>Measures the same decoding without materializing row dictionaries.</summary>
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

    /// <summary>Writes the first full batch from a column view.</summary>
    /// <returns>Encoded bytes.</returns>
    [Benchmark]
    public async Task<long> ExportBatch()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_batch, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Writes the same row count from prepared row dictionaries.</summary>
    /// <returns>Encoded bytes.</returns>
    [Benchmark]
    public async Task<long> ExportRows()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable().Take(_batch.Length), new Dictionary<string, Type> { [Column] = typeof(byte[]) }, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures binary buffer encoding, framing and batching.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> Write()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), new Dictionary<string, Type> { [Column] = typeof(byte[]) }, stream, CancellationToken.None);
        return stream.Length;
    }
}
