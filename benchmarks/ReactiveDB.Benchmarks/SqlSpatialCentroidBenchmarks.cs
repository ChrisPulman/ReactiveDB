// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures a prebound centroid with a pre-parsed surface.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Bound centroid")]
public class SqlSpatialCentroidBenchmarks
{
    /// <summary>The bound operation.</summary>
    private readonly Func<ManagedGeometry, object?> _centroid = SqlSpatialCentroid.Bind<ManagedGeometry>("ST_CENTROID", [static row => row])!;

    /// <summary>The pre-parsed surface with an interior ring.</summary>
    private readonly ManagedGeometry _polygon = WktGeometry.Parse("POLYGON((0 0,6 0,6 6,0 6,0 0),(0 0,3 0,3 3,0 3,0 0))", CancellationToken.None);

    /// <summary>Evaluates and materializes the centroid point.</summary>
    /// <returns>The centroid geometry.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object? Centroid() => _centroid(_polygon);
}
