// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares standalone IPC exports of identical decoded sensor batches.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow export rows = {Rows}")]
[MemoryDiagnoser]
public class ArrowExportBenchmarks
{
    /// <summary>Frequency of missing sensor payloads.</summary>
    private const int NullFrequency = 3;

    /// <summary>Bytes in each non-null reading.</summary>
    private const int PayloadSize = 32;

    /// <summary>Input window shared by both export paths.</summary>
    private ArrowManagedBatch _batch = null!;

    /// <summary>Exact byte budget for one complete stream.</summary>
    private int _maxBytes;

    /// <summary>Gets or sets the number of sensor readings per export.</summary>
    [Params(128, 4096)]
    public int Rows { get; set; }

    /// <summary>Decodes a single source batch and checks both encoded lengths before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The export paths disagree on the batch size.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const string sequence = "sequence";
        const string reading = "reading";
        var columns = new Dictionary<string, Type> { [sequence] = typeof(int), [reading] = typeof(byte[]) };
        var rows = new IReadOnlyDictionary<string, object?>[Rows];
        var payload = new byte[PayloadSize];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [sequence] = index, [reading] = index % NullFrequency == 0 ? null : payload };
        }

        await using var source = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), columns, source, CancellationToken.None);
        source.Position = 0;
        _batch = await ArrowIpc.ReadBatchesAsync(source, CancellationToken.None).SingleAsync();
        _maxBytes = checked((int)source.Length);
        if (_batch.Length != Rows || await StreamExport() != _maxBytes || await LeasedExport() != _maxBytes)
        {
            throw new InvalidOperationException("Arrow exports must encode the same batch and byte count.");
        }
    }

    /// <summary>Writes the managed batch to a new memory stream.</summary>
    /// <returns>Encoded bytes including framing.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> StreamExport()
    {
        await using var destination = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_batch, destination, CancellationToken.None);
        return destination.Length;
    }

    /// <summary>Consumes the complete leased stream and returns its pooled storage.</summary>
    /// <returns>Encoded bytes including framing.</returns>
    [Benchmark]
    public async Task<long> LeasedExport()
    {
        var bytes = 0L;
        await foreach (var lease in ArrowIpc.ExportBatchesAsync(_batch, Rows, _maxBytes, MemoryPool<byte>.Shared, CancellationToken.None))
        {
            using (lease)
            {
                bytes += lease.Memory.Length;
            }
        }

        return bytes;
    }
}
