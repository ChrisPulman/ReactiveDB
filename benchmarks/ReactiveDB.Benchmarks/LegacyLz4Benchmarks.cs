// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes legacy pages with many tiny chunks.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Legacy LZ4 chunks")]
public class LegacyLz4Benchmarks
{
    /// <summary>Number of independently compressed literals.</summary>
    private const int ChunkCount = 4096;

    /// <summary>Input page.</summary>
    private byte[] _page = [];

    /// <summary>Builds independent literal chunks.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const byte CompressedLength = 2;
        using var stream = new MemoryStream();
        stream.Write([0, 0, 0x10, 0]);
        for (var index = 0; index < ChunkCount; index++)
        {
            stream.Write([0, 0, 0, CompressedLength, 0x10, 0x61]);
        }

        _page = stream.ToArray();
    }

    /// <summary>Decodes and materializes all output bytes.</summary>
    /// <returns>Decoded page.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Decode() => ParquetLegacyLz4.Decompress(_page, ChunkCount);
}
