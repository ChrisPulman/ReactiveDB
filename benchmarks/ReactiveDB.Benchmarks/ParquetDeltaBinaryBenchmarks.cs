// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures delta binary packed materialization.</summary>
[MemoryDiagnoser]
public sealed class ParquetDeltaBinaryBenchmarks
{
    /// <summary>Encodes a short signed sequence.</summary>
    /// <returns>Materialized page bytes.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Encode() => ParquetDeltaBinary.Encode([0, 1, -1, long.MaxValue, long.MinValue]);
}
