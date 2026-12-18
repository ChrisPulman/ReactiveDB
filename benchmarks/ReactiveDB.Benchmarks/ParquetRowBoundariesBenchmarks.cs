// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures complete nested leaf row indexing.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Nested leaf row indexing")]
public class ParquetRowBoundariesBenchmarks
{
    /// <summary>Fixture value Three.</summary>
    private const int Three = 3;

    /// <summary>Indexes a row containing repeated values and two absent rows.</summary>
    /// <returns>Materialized row offsets.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int[] Indexstatic () => ParquetRowBoundaries.Create([0, 1, 1, 0, 0], [1, 1, 1, 0, 0], [1], 1, Three, default);
}
