// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures compressed physical page materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Compressed Parquet page")]
public class ParquetPageCodecsBenchmarks
{
    /// <summary>Raw block codec.</summary>
    private const int RawCodec = 7;

    /// <summary>Independent raw block fixture.</summary>
    private readonly byte[] _page = Convert.FromHexString("15001508150A2C15021500150615060000402A000000");

    /// <summary>Materializes the decoded value.</summary>
    /// <returns>Decoded values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[] Decode() => ParquetPages.Decode(_page, "INT32", 0, false, RawCodec, 1, default);
}
