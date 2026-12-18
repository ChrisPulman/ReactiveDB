// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures numeric coordinate conversion.</summary>
[MemoryDiagnoser]
public class CoordinateTransformBenchmarks
{
    /// <summary>Numeric reference value.</summary>
    private const int Geographic = 4326;

    /// <summary>Numeric reference value.</summary>
    private const int Mercator = 3857;

    /// <summary>Numeric reference value.</summary>
    private const int Latitude = 49;

    /// <summary>Numeric reference value.</summary>
    private const int Longitude = 2;

    /// <summary>Projects a coordinate pair.</summary>
    /// <returns>The projected pair.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public (double First, double Second) Project() => CoordinateTransform.Transform(Longitude, Latitude, Geographic, Mercator, false, false);
}
