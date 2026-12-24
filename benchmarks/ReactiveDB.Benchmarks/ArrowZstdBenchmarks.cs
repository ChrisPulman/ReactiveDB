// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares uncompressed, Zstandard, and LZ4 IPC stream encoding and batch decoding.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow Zstandard rows = {Rows}")]
[MemoryDiagnoser]
public class ArrowZstdBenchmarks
{
    /// <summary>Small input row count.</summary>
    private const int SmallRowCount = 128;

    /// <summary>Input row count spanning multiple record batches.</summary>
    private const int MultiBatchRowCount = 4097;

    /// <summary>Number of sensors represented in the fixture.</summary>
    private const int SensorCount = 16;

    /// <summary>Number of distinct temperature offsets.</summary>
    private const int TemperaturePeriod = 100;

    /// <summary>Base temperature for the generated readings.</summary>
    private const double BaseTemperature = 20;

    /// <summary>Divisor used to produce fractional temperature offsets.</summary>
    private const double TemperatureDivisor = 10;

    /// <summary>Name of the sensor identifier column.</summary>
    private const string SensorColumn = "sensor";

    /// <summary>Name of the timestamp column.</summary>
    private const string TimestampColumn = "timestamp";

    /// <summary>Name of the temperature column.</summary>
    private const string TemperatureColumn = "temperature";

    /// <summary>Name of the status column.</summary>
    private const string StatusColumn = "status";

    /// <summary>Schema shared by the fixture and writer measurements.</summary>
    private static readonly Dictionary<string, Type> Columns = new()
    {
        [SensorColumn] = typeof(int),
        [TimestampColumn] = typeof(long),
        [TemperatureColumn] = typeof(double),
        [StatusColumn] = typeof(string),
    };

    /// <summary>Sensor readings reused by the writer measurements.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>Uncompressed input reused by the batch reader.</summary>
    private byte[] _uncompressed = [];

    /// <summary>Zstandard input reused by the batch reader.</summary>
    private byte[] _compressed = [];

    /// <summary>LZ4 input reused by the batch reader.</summary>
    private byte[] _lz4Compressed = [];

    /// <summary>Gets or sets the number of sensor readings.</summary>
    [Params(SmallRowCount, MultiBatchRowCount)]
    public int Rows { get; set; }

    /// <summary>Prepares identical deterministic sensor readings in each stream format.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            _rows[index] = new Dictionary<string, object?>
            {
                [SensorColumn] = index % SensorCount,
                [TimestampColumn] = (long)index,
                [TemperatureColumn] = BaseTemperature + ((index % TemperaturePeriod) / TemperatureDivisor),
                [StatusColumn] = "normal",
            };
        }

        await using var uncompressed = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, uncompressed, CancellationToken.None);
        _uncompressed = uncompressed.ToArray();

        await using var compressed = new MemoryStream();
        _ = await ArrowIpc.WriteZstdStreamAsync(_rows.ToAsyncEnumerable(), Columns, compressed, CancellationToken.None);
        _compressed = compressed.ToArray();

        await using var lz4Compressed = new MemoryStream();
        _ = await ArrowIpc.WriteLz4StreamAsync(_rows.ToAsyncEnumerable(), Columns, lz4Compressed, CancellationToken.None);
        _lz4Compressed = lz4Compressed.ToArray();
    }

    /// <summary>Measures decoding uncompressed sensor batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadUncompressedBatches() => ReadBatchesAsync(_uncompressed);

    /// <summary>Measures decoding Zstandard-compressed sensor batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadZstdBatches() => ReadBatchesAsync(_compressed);

    /// <summary>Measures decoding LZ4-compressed sensor batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadLz4Batches() => ReadBatchesAsync(_lz4Compressed);

    /// <summary>Measures encoding sensor readings without compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteUncompressed()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures encoding sensor readings with Zstandard compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteZstd()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteZstdStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures encoding sensor readings with LZ4 compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteLz4()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteLz4StreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Decodes an IPC stream into managed batches.</summary>
    /// <param name="encoded">Encoded stream bytes.</param>
    /// <returns>The decoded row count.</returns>
    private static async Task<int> ReadBatchesAsync(byte[] encoded)
    {
        await using var stream = new MemoryStream(encoded, false);
        var count = 0;
        await foreach (var batch in ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None))
        {
            count += batch.Length;
        }

        return count;
    }
}
