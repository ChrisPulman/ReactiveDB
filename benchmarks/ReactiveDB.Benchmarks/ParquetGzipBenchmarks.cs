// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures gzip page decompression.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Gzip page")]
public class ParquetGzipBenchmarks
{
    /// <summary>Page size.</summary>
    private const int PageSize = 4096;

    /// <summary>Compressed page fixture.</summary>
    private readonly byte[] _block = ParquetGzip.Compress(new byte[PageSize]);

    /// <summary>Materializes a page.</summary>
    /// <returns>Decoded bytes.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Decode() => ParquetGzip.Decompress(_block, PageSize);
}
