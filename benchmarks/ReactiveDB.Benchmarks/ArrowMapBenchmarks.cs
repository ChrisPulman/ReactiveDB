// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Arrow map and list-view IPC stream encoding and managed row decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arrow map rows = {Rows}")]
public class ArrowMapBenchmarks
{
    /// <summary>Small input row count.</summary>
    private const int SmallRowCount = 128;

    /// <summary>Input row count spanning multiple record batches.</summary>
    private const int MultiBatchRowCount = 4097;

    /// <summary>Name of the map column.</summary>
    private const string AttributesColumn = "attributes";

    /// <summary>Name of the list-view column.</summary>
    private const string ReadingsColumn = "readings";

    /// <summary>Name of the large list-view column.</summary>
    private const string LabelsColumn = "labels";

    /// <summary>First attribute key.</summary>
    private const string CurrentKey = "current";

    /// <summary>Second attribute key.</summary>
    private const string PreviousKey = "previous";

    /// <summary>First generated label.</summary>
    private const string SensorLabel = "sensor";

    /// <summary>Second generated label.</summary>
    private const string NormalLabel = "normal";

    /// <summary>Schema shared by the writer measurements.</summary>
    private static readonly IReadOnlyDictionary<string, ArrowNestedType> Columns = new Dictionary<string, ArrowNestedType>
    {
        [AttributesColumn] = ArrowNestedType.Map(ArrowNestedType.Scalar(typeof(string)), ArrowNestedType.Scalar(typeof(int))),
        [ReadingsColumn] = ArrowNestedType.ListView(ArrowNestedType.Scalar(typeof(int))),
        [LabelsColumn] = ArrowNestedType.LargeListView(ArrowNestedType.Scalar(typeof(string))),
    };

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

    /// <summary>Prepares identical map and list-view rows in each stream format.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = new Dictionary<string, object?>
            {
                [AttributesColumn] = new KeyValuePair<object, object?>[]
                {
                    new(CurrentKey, index),
                    new(PreviousKey, index - 1),
                },
                [ReadingsColumn] = new object?[] { index, index + 1 },
                [LabelsColumn] = new object?[] { SensorLabel, NormalLabel },
            };
        }

        await using var uncompressed = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, uncompressed, CancellationToken.None);
        _uncompressed = uncompressed.ToArray();

        await using var lz4 = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, ArrowIpcCompression.Lz4, lz4, CancellationToken.None);
        _lz4 = lz4.ToArray();

        await using var zstandard = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, ArrowIpcCompression.Zstandard, zstandard, CancellationToken.None);
        _zstandard = zstandard.ToArray();
    }

    /// <summary>Measures writing rows without compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteUncompressed()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing rows with LZ4 compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteLz4()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, ArrowIpcCompression.Lz4, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing rows with Zstandard compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteZstandard()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, ArrowIpcCompression.Zstandard, stream, CancellationToken.None);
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
