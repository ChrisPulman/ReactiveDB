// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized nested level decoding.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Nested levels")]
public class ParquetLevelsBenchmarks
{
    /// <summary>Bytes in a single repeated run.</summary>
    private const int PairBytes = 2;

    /// <summary>Decodes a nested continuation page.</summary>
    /// <returns>The materialized levels and consumed byte count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (uint[] Repetition, uint[] Definition, int Consumed) Decode() =>
        ParquetLevels.DecodeV2([PairBytes, 1, PairBytes, 1], 1, 1, 1, PairBytes, PairBytes);
}
