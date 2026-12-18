// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures managed planar polygon arithmetic.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Planar geometry measurements")]
public class GeometryMeasurementsBenchmarks
{
    /// <summary>The rectangle width.</summary>
    private const double Width = 4;

    /// <summary>The rectangle height.</summary>
    private const double Height = 3;

    /// <summary>A translated rectangular polygon.</summary>
    private readonly ManagedGeometry _polygon = new(
        GeometryKind.Polygon,
        GeometryDimension.XY,
        [],
        [new(
            GeometryKind.LineString,
            GeometryDimension.XY,
            [new(1e12, 1e12, 0, 0), new(1e12 + Width, 1e12, 0, 0), new(1e12 + Width, 1e12 + Height, 0, 0), new(1e12, 1e12 + Height, 0, 0), new(1e12, 1e12, 0, 0)],
            [])]);

    /// <summary>A planar line with a known five-unit segment.</summary>
    private readonly ManagedGeometry _line = new(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(Height, Width, 0, 0)], []);

    /// <summary>Computes and materializes the line length.</summary>
    /// <returns>The length.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public double Length() => GeometryMeasurements.Length(_line, CancellationToken.None);

    /// <summary>Computes and materializes the polygon area.</summary>
    /// <returns>The area.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public double Area() => GeometryMeasurements.Area(_polygon, CancellationToken.None);

    /// <summary>Computes and materializes the polygon perimeter.</summary>
    /// <returns>The perimeter.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public double Perimeter() => GeometryMeasurements.Perimeter(_polygon, CancellationToken.None);
}
