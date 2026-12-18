// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures evaluation of a bound spatial scalar.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Spatial scalar predicates")]
public class SqlSpatialPredicatesBenchmarks
{
    /// <summary>The materialized predicate evaluator.</summary>
    private readonly Func<int, object?> _predicate = SqlSpatialPredicates.Bind<int>(
        "ST_CONTAINS",
        [static _ => WktGeometry.Parse("POLYGON ((0 0,10 0,10 10,0 10,0 0))", CancellationToken.None),
         static _ => WktGeometry.Parse("POINT (1 1)", CancellationToken.None)])!;

    /// <summary>Evaluates and returns the predicate result.</summary>
    /// <returns>The materialized scalar.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? Contains() => _predicate(0);
}
