// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures LZ4 page decompression.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Lz4 page")]
public class ParquetLz4Benchmarks
{
    /// <summary>Page size.</summary>
    private const int PageSize = 4096;

    /// <summary>Compressed page fixture.</summary>
    private readonly byte[] _block = ParquetLz4.Compress(new byte[PageSize]);

    /// <summary>Materializes a page.</summary>
    /// <returns>Decoded bytes.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Decode() => ParquetLz4.Decompress(_block, PageSize);
}
