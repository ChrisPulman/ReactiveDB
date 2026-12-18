// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures exact fixed-offset clock parsing and comparison.</summary>
[MemoryDiagnoser]
public class TimeWithOffsetBenchmarks
{
    /// <summary>Parses a fractional clock and returns its materialized sort key.</summary>
    /// <returns>The unsigned comparison key.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ulong ParseKey() => TimeWithOffset.Parse("12:34:56.123456+01:02:03").ComparisonKey;
}
