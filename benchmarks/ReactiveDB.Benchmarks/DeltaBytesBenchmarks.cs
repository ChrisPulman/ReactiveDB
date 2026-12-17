// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Decodes a complete page of prefix-compressed binary values.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Page bytes = {_page.Length}")]
public class DeltaBytesBenchmarks
{
    /// <summary>Number of defined values in the page.</summary>
    private const int Count = 1024;

    /// <summary>Encoded page payload.</summary>
    private readonly byte[] _page;

    /// <summary>Initializes a new instance of the <see cref="DeltaBytesBenchmarks"/> class.</summary>
    public DeltaBytesBenchmarks()
    {
        var prefixes = new long[Count];
        Array.Fill(prefixes, 1);
        prefixes[0] = 0;
        var lengths = new long[Count];
        Array.Fill(lengths, 1);
        _page = [.. ParquetDeltaBinary.Encode(prefixes, true), .. ParquetDeltaBinary.Encode(lengths, true), .. new byte[Count]];
    }

    /// <summary>Reconstructs each value in the page.</summary>
    /// <returns>Decoded values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object[] Materialize() => ParquetDeltaBytes.Decode("BYTE_ARRAY", _page, Count, 0, true);
}
