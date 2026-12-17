// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Zstandard page decompression.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Zstandard page")]
public class ParquetZstandardBenchmarks
{
    /// <summary>Page size.</summary>
    private const int PageSize = 4096;

    /// <summary>Compressed page fixture.</summary>
    private readonly byte[] _block = CreatePage();

    /// <summary>Materializes a page.</summary>
    /// <returns>Decoded bytes.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Decode() => ParquetZstandard.Decompress(_block, PageSize);

    /// <summary>Compresses the fixture outside the measurements.</summary>
    /// <returns>Encoded page.</returns>
    private static byte[] CreatePage()
    {
        using var compressor = new ZstdSharp.Compressor();
        return compressor.Wrap(new byte[PageSize]).ToArray();
    }
}
