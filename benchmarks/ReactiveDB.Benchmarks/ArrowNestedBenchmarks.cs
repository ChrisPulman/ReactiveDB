// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested Arrow IPC stream encoding and managed row decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arrow nested rows = {Rows}")]
public class ArrowNestedBenchmarks
{
    /// <summary>Small input row count.</summary>
    private const int SmallRowCount = 128;

    /// <summary>Input row count spanning multiple record batches.</summary>
    private const int MultiBatchRowCount = 4097;

    /// <summary>Number of values in each fixed-size list.</summary>
    private const int VectorSize = 3;

    /// <summary>Offset used for the final generated vector value.</summary>
    private const int FinalVectorOffset = 2;

    /// <summary>Number of distinct sensor identifiers.</summary>
    private const int SensorCount = 16;

    /// <summary>Name of the variable-size list column.</summary>
    private const string ReadingsColumn = "readings";

    /// <summary>Name of the large-list column.</summary>
    private const string LabelsColumn = "labels";

    /// <summary>Name of the fixed-size list column.</summary>
    private const string VectorColumn = "vector";

    /// <summary>Name of the struct column.</summary>
    private const string SensorColumn = "sensor";

    /// <summary>Name of the sensor identifier field.</summary>
    private const string IdField = "id";

    /// <summary>Name of the sensor status field.</summary>
    private const string StatusField = "status";

    /// <summary>Schema shared by the nested writer measurements.</summary>
    private static readonly IReadOnlyDictionary<string, ArrowNestedType> Columns = new Dictionary<string, ArrowNestedType>
    {
        [ReadingsColumn] = ArrowNestedType.List(ArrowNestedType.Scalar(typeof(int))),
        [LabelsColumn] = ArrowNestedType.LargeList(ArrowNestedType.Scalar(typeof(string))),
        [VectorColumn] = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(double)), VectorSize),
        [SensorColumn] = ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType> { [IdField] = ArrowNestedType.Scalar(typeof(int)), [StatusField] = ArrowNestedType.Scalar(typeof(string)) }),
    };

    /// <summary>Nested sensor rows reused by the writer measurements.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>Uncompressed input reused by the reader measurement.</summary>
    private byte[] _uncompressed = [];

    /// <summary>LZ4-compressed input reused by the reader measurement.</summary>
    private byte[] _lz4 = [];

    /// <summary>Zstandard-compressed input reused by the reader measurement.</summary>
    private byte[] _zstandard = [];

    /// <summary>Gets or sets the number of sensor readings.</summary>
    [Params(SmallRowCount, MultiBatchRowCount)]
    public int Rows { get; set; }

    /// <summary>Prepares identical nested rows in each stream format.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = new Dictionary<string, object?>
            {
                [ReadingsColumn] = new object?[] { index, index + 1 },
                [LabelsColumn] = new object?[] { "sensor", "normal" },
                [VectorColumn] = new object?[] { (double)index, (double)(index + 1), (double)(index + FinalVectorOffset) },
                [SensorColumn] = new Dictionary<string, object?> { [IdField] = index % SensorCount, [StatusField] = "normal" },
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

    /// <summary>Measures writing nested rows without compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteUncompressed()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing nested rows with LZ4 compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteLz4()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, ArrowIpcCompression.Lz4, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures writing nested rows with Zstandard compression.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteZstandard()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteNestedStreamAsync(_rows.ToAsyncEnumerable(), Columns, ArrowIpcCompression.Zstandard, stream, CancellationToken.None);
        return stream.Length;
    }

    /// <summary>Measures reading uncompressed nested rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadUncompressed() => ReadAsync(_uncompressed);

    /// <summary>Measures reading LZ4-compressed nested rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadLz4() => ReadAsync(_lz4);

    /// <summary>Measures reading Zstandard-compressed nested rows.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ReadZstandard() => ReadAsync(_zstandard);

    /// <summary>Reads all rows in a nested IPC stream.</summary>
    /// <param name="encoded">Encoded stream bytes.</param>
    /// <returns>The decoded row count.</returns>
    private static async Task<int> ReadAsync(byte[] encoded)
    {
        await using var stream = new MemoryStream(encoded, false);
        return await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).CountAsync();
    }
}
