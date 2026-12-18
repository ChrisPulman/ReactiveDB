// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures numeric coordinate conversion over runtime generated coordinates.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Coordinate transforms: 256 input pairs")]
public class CoordinateTransformBenchmarks
{
    /// <summary>Number of coordinates processed per invocation.</summary>
    private const int CoordinateCount = 256;

    /// <summary>Geographic EPSG identifier.</summary>
    private const int Geographic = 4326;

    /// <summary>Projected EPSG identifier.</summary>
    private const int Mercator = 3857;

    /// <summary>Longitude sampling span in degrees.</summary>
    private const int LongitudeSpan = 350;

    /// <summary>Latitude sampling span in degrees.</summary>
    private const int LatitudeSpan = 160;

    /// <summary>Sampling divisor.</summary>
    private const double HalfSpan = 2;

    /// <summary>Geographic input coordinates.</summary>
    private readonly (double First, double Second)[] _geographic = new (double First, double Second)[CoordinateCount];

    /// <summary>Projected input coordinates.</summary>
    private readonly (double First, double Second)[] _projected = new (double First, double Second)[CoordinateCount];

    /// <summary>Generates varied coordinates outside the measured operations.</summary>
    [GlobalSetup]
    public void Setup()
    {
        for (var index = 0; index < CoordinateCount; index++)
        {
            var longitude = System.Security.Cryptography.RandomNumberGenerator.GetInt32(-LongitudeSpan, LongitudeSpan) / HalfSpan;
            var latitude = System.Security.Cryptography.RandomNumberGenerator.GetInt32(-LatitudeSpan, LatitudeSpan) / HalfSpan;
            _geographic[index] = (longitude, latitude);
            _projected[index] = CoordinateTransform.Transform(longitude, latitude, Geographic, Mercator, false, false);
        }
    }

    /// <summary>Projects runtime coordinate pairs and consumes both result axes.</summary>
    /// <returns>The sum of all output ordinates.</returns>
    [Benchmark(OperationsPerInvoke = CoordinateCount)]
    public double Project()
    {
        var sum = 0.0;
        foreach (var coordinate in _geographic)
        {
            var result = CoordinateTransform.Transform(coordinate.First, coordinate.Second, Geographic, Mercator, false, false);
            sum += result.First + result.Second;
        }

        return sum;
    }

    /// <summary>Inverts projected runtime pairs and consumes both result axes.</summary>
    /// <returns>The sum of all output ordinates.</returns>
    [Benchmark(OperationsPerInvoke = CoordinateCount)]
    public double Inverse()
    {
        var sum = 0.0;
        foreach (var coordinate in _projected)
        {
            var result = CoordinateTransform.Transform(coordinate.First, coordinate.Second, Mercator, Geographic, false, false);
            sum += result.First + result.Second;
        }

        return sum;
    }
}
