// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized ALP page decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ALP page")]
public class ParquetAlpBenchmarks
{
    /// <summary>Fixture value count.</summary>
    private const int Count = 2;

    /// <summary>Independent packed binary32 fixture.</summary>
    private readonly byte[] _page = [0, 0, 3, 2, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 1, 2];

    /// <summary>Materializes both physical values.</summary>
    /// <returns>Decoded values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object[] Decode() => ParquetAlp.Decode("FLOAT", _page, Count);
}
