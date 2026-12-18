// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested level and value materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Nested pages")]
public class ParquetNestedPagesBenchmarks
{
    /// <summary>Nested definition maximum.</summary>
    private const int NestedMaximum = 2;

    /// <summary>Independent optional repeated page.</summary>
    private readonly byte[] _page = Convert.FromHexString("1500152215222C15041500150615060000020000000302030000000306002A000000");

    /// <summary>Materializes all nested arrays.</summary>
    /// <returns>Decoded physical values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[] Decode() => ParquetPages.DecodeNested(_page, "INT32", 0, 0, NestedMaximum, (1, NestedMaximum), default).Values;
}
