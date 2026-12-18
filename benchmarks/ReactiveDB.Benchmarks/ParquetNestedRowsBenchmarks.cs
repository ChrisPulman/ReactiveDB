// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized nested row reconstruction.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Nested row reconstruction")]
public class ParquetNestedRowsBenchmarks
{
    /// <summary>Repeated identifier and sample count.</summary>
    private const int Two = 2;

    /// <summary>Reconstructs a repeated physical column.</summary>
    /// <returns>The fully materialized row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ImmutableArray<IReadOnlyDictionary<string, object?>> Reconstruct() => ParquetNestedRows.Create(
        [new("r", [], 0, null, null, 0, 1, null, null, null, null, null), new("x", ["x"], 1, 1, null, Two, 0, null, null, null, null, null)],
        [new([0, 1], [1, 1], [1, Two])],
        1,
        default);
}
