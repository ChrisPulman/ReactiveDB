// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures raw block overlap decompression.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Raw Snappy overlap block")]
public class ParquetSnappyBenchmarks
{
    /// <summary>Raw block with a 64-byte overlapping copy.</summary>
    private readonly byte[] _block = Convert.FromHexString("410041FE0100");

    /// <summary>Materializes one decompressed block.</summary>
    /// <returns>Decoded bytes.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Decode()
    {
        const int decodedLength = 65;
        return ParquetSnappy.Decompress(_block, decodedLength);
    }
}
