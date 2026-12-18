// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ordinary and difficult inverse geodesic calculations.</summary>
[MemoryDiagnoser]
public class EllipsoidGeodesicBenchmarks
{
    /// <summary>Reference coordinate in degrees.</summary>
    private const double DepartureLongitude = -73.8;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double DepartureLatitude = 40.6;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double ArrivalLongitude = -0.5;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double ArrivalLatitude = 51.6;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double DifficultDepartureLongitude = 174.81;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double DifficultDepartureLatitude = -41.32;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double DifficultArrivalLongitude = -5.50;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double DifficultArrivalLatitude = 40.96;

    /// <summary>Calculates a transatlantic geodesic.</summary>
    /// <returns>Surface distance in metres.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double Ordinary() => EllipsoidGeodesic.Distance(GeodesicEllipsoid.Wgs84, DepartureLongitude, DepartureLatitude, ArrivalLongitude, ArrivalLatitude);

    /// <summary>Calculates a near-antipodal geodesic.</summary>
    /// <returns>Surface distance in metres.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double NearAntipodal() => EllipsoidGeodesic.Distance(GeodesicEllipsoid.Wgs84, DifficultDepartureLongitude, DifficultDepartureLatitude, DifficultArrivalLongitude, DifficultArrivalLatitude);
}
