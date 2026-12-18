// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a bound spatial measurement evaluator.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Bound spatial measurements")]
public class SqlSpatialMeasurementsBenchmarks
{
    /// <summary>Horizontal extent.</summary>
    private const int Width = 3;

    /// <summary>Vertical extent.</summary>
    private const int Height = 4;

    /// <summary>A bound length evaluator.</summary>
    private readonly Func<ManagedGeometry, object?> _length = SqlSpatialMeasurements.Bind<ManagedGeometry>("ST_LENGTH", [static row => row])!;

    /// <summary>A line with a known length.</summary>
    private readonly ManagedGeometry _line = new(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(Width, Height, 0, 0)], []);

    /// <summary>Evaluates and materializes the result.</summary>
    /// <returns>The length.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? Length() => _length(_line);
}
