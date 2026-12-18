// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures exact point surface classification.</summary>
[System.Diagnostics.DebuggerDisplay("Point predicates")]
[MemoryDiagnoser]
public class GeometryPointPredicatesBenchmarks
{
    /// <summary>Defines a test coordinate.</summary>
    private const int SquareUpper = 10;

    /// <summary>Defines a test coordinate.</summary>
    private const int Midpoint = 5;

    /// <summary>The square surface.</summary>
    private readonly ManagedGeometry _surface = new(
        GeometryKind.Polygon,
        GeometryDimension.XY,
        [],
        [new(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(SquareUpper, 0, 0, 0), new(SquareUpper, SquareUpper, 0, 0), new(0, SquareUpper, 0, 0), new(0, 0, 0, 0)], [])]);

    /// <summary>The interior point.</summary>
    private readonly ManagedGeometry _point = new(GeometryKind.Point, GeometryDimension.XY, [new(Midpoint, Midpoint, 0, 0)], []);

    /// <summary>Classifies an interior point.</summary>
    /// <returns>Whether the surface contains the point.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Contains() => GeometryPointPredicates.Contains(_surface, _point);
}
