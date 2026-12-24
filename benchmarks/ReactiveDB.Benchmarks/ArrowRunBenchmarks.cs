// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares run-end encoded telemetry streams with ordinary scalar columns.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Arrow run rows = {Rows}, runs = {UseRuns}")]
public class ArrowRunBenchmarks
{
    /// <summary>Small input row count.</summary>
    private const int SmallRowCount = 128;

    /// <summary>Input row count spanning multiple record batches.</summary>
    private const int MultiBatchRowCount = 4097;

    /// <summary>Number of consecutive rows with the same reading.</summary>
    private const int ReadingRunLength = 32;

    /// <summary>Number of consecutive rows with the same status.</summary>
    private const int StatusRunLength = 128;

    /// <summary>Number of distinct sensor readings.</summary>
    private const int ReadingCount = 16;

    /// <summary>Number of alternating status values.</summary>
    private const int StatusCount = 2;

    /// <summary>Name of the reading column.</summary>
    private const string ReadingColumn = "reading";

    /// <summary>Name of the status column.</summary>
    private const string StatusColumn = "status";

    /// <summary>Status used for normal readings.</summary>
    private const string NormalStatus = "normal";

    /// <summary>Status used for warning readings.</summary>
    private const string WarningStatus = "warning";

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

    /// <summary>Gets or sets a value indicating whether to use run-end encoded types.</summary>
    [Params(false, true)]
    public bool UseRuns { get; set; }

    /// <summary>Prepares the same plateaued telemetry values for each stream format.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var readingType = ArrowNestedType.Scalar(typeof(double));
        var statusType = ArrowNestedType.Scalar(typeof(string));
        _columns = new Dictionary<string, ArrowNestedType>
        {
            [ReadingColumn] = UseRuns ? ArrowNestedType.RunEndEncoded(readingType) : readingType,
            [StatusColumn] = UseRuns ? ArrowNestedType.RunEndEncoded(statusType) : statusType,
        };

        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = new Dictionary<string, object?>
            {
                [ReadingColumn] = (double)((index / ReadingRunLength) % ReadingCount),
                [StatusColumn] = (index / StatusRunLength) % StatusCount == 0 ? NormalStatus : WarningStatus,
            };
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
