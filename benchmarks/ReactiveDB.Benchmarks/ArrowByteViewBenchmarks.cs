// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares binary and UTF-8 view IPC encoding and managed row decoding with ordinary scalar columns.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arrow byte view rows = {Rows}, views = {UseViews}")]
public class ArrowByteViewBenchmarks
{
    /// <summary>Small input row count.</summary>
    private const int SmallRowCount = 128;

    /// <summary>Input row count spanning multiple record batches.</summary>
    private const int MultiBatchRowCount = 4097;

    /// <summary>Name of the short binary column.</summary>
    private const string ShortBinaryColumn = "short_binary";

    /// <summary>Name of the large binary column.</summary>
    private const string LargeBinaryColumn = "large_binary";

    /// <summary>Name of the short string column.</summary>
    private const string ShortStringColumn = "short_string";

    /// <summary>Name of the large string column.</summary>
    private const string LargeStringColumn = "large_string";

    /// <summary>A value small enough to be stored inline in a view.</summary>
    private const string ShortValue = "sensor";

    /// <summary>A repeated value too large to be stored inline in a view.</summary>
    private const string LargeValue = "A repeated sensor reading with a longer payload for Arrow byte views.";

    /// <summary>Schema used by the writer measurements.</summary>
    private IReadOnlyDictionary<string, ArrowNestedType> _columns = null!;

    /// <summary>Input rows reused by the writer measurements.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>Uncompressed input reused by the reader measurement.</summary>
    private byte[] _uncompressed = [];

    /// <summary>LZ4-compressed input reused by the reader measurement.</summary>
    private byte[] _lz4 = [];

    /// <summary>Zstandard-compressed input reused by the reader measurement.</summary>
    private byte[] _zstandard = [];

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(SmallRowCount, MultiBatchRowCount)]
    public int Rows { get; set; }

    /// <summary>Gets or sets a value indicating whether to use view types instead of ordinary scalar types.</summary>
    [Params(false, true)]
    public bool UseViews { get; set; }

    /// <summary>Prepares identical short and repeated large values in each stream format.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var binaryType = UseViews ? ArrowNestedType.BinaryView() : ArrowNestedType.Scalar(typeof(byte[]));
        var stringType = UseViews ? ArrowNestedType.Utf8View() : ArrowNestedType.Scalar(typeof(string));
        _columns = new Dictionary<string, ArrowNestedType> { [ShortBinaryColumn] = binaryType, [LargeBinaryColumn] = binaryType, [ShortStringColumn] = stringType, [LargeStringColumn] = stringType };

        var shortBytes = "sensor"u8.ToArray();
        var largeBytes = "A repeated sensor reading with a longer payload for Arrow byte views."u8.ToArray();
        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = new Dictionary<string, object?> { [ShortBinaryColumn] = shortBytes, [LargeBinaryColumn] = largeBytes, [ShortStringColumn] = ShortValue, [LargeStringColumn] = LargeValue };
        }

        await using var uncompressed = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), _columns, uncompressed, CancellationToken.None);
        _uncompressed = uncompressed.ToArray();

        await using var lz4 = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), _columns, ArrowIpcCompression.Lz4, lz4, CancellationToken.None);
        _lz4 = lz4.ToArray();

        await using var zstandard = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), _columns, ArrowIpcCompression.Zstandard, zstandard, CancellationToken.None);
        _zstandard = zstandard.ToArray();
    }

    /// <summary>Measures writing rows without compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteUncompressed()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), _columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing rows with LZ4 compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteLz4()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), _columns, ArrowIpcCompression.Lz4, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing rows with Zstandard compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteZstandard()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), _columns, ArrowIpcCompression.Zstandard, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures reading uncompressed rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadUncompressed() => ReadAsync(_uncompressed);

    /// <summary>Measures reading LZ4-compressed rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadLz4() => ReadAsync(_lz4);

    /// <summary>Measures reading Zstandard-compressed rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadZstandard() => ReadAsync(_zstandard);

    /// <summary>Reads all rows in an IPC stream.</summary>
    /// <param name="encoded">Encoded stream bytes.</param>
    /// <returns>The decoded row count.</returns>
    private static async Task<int> ReadAsync(byte[] encoded)
    {
        await using var stream = new MemoryStream(encoded, false);
        return await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).CountAsync();
    }
}
