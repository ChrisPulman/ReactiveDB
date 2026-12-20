// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures prebound bounds operations over a preparsed geometry.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Managed spatial bounds")]
public class SqlSpatialBoundsBenchmarks
{
    /// <summary>The preparsed input.</summary>
    private readonly ManagedGeometry _geometry = WktGeometry.Parse("GEOMETRYCOLLECTION (POINT (-3 8),LINESTRING (5 -2,1 3))", CancellationToken.None);

    /// <summary>The bound envelope evaluator.</summary>
    private readonly Func<ManagedGeometry, object?> _envelope = SqlSpatialBounds.Bind<ManagedGeometry>("ST_ENVELOPE", [static row => row])!;

    /// <summary>The bound minimum evaluator.</summary>
    private readonly Func<ManagedGeometry, object?> _minimum = SqlSpatialBounds.Bind<ManagedGeometry>("ST_XMIN", [static row => row])!;

    /// <summary>Materializes the constructed envelope.</summary>
    /// <returns>The envelope.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? Envelope() => _envelope(_geometry);

    /// <summary>Materializes the minimum ordinate.</summary>
    /// <returns>The minimum X ordinate.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? MinimumX() => _minimum(_geometry);
}
