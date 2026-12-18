// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks numeric coordinate conversion and domain validation.</summary>
public sealed class CoordinateTransformTests
{
    /// <summary>Numeric reference value.</summary>
    private const double ExpectedEast = 222_638.98158654713;

    /// <summary>Numeric reference value.</summary>
    private const double ExpectedNorth = 6_274_861.394006576;

    /// <summary>Numeric reference value.</summary>
    private const int Geographic = 4326;

    /// <summary>Numeric reference value.</summary>
    private const double InvalidLongitude = 181D;

    /// <summary>Numeric reference value.</summary>
    private const int Mercator = 3857;

    /// <summary>Numeric reference value.</summary>
    private const int Latitude = 49;

    /// <summary>Numeric reference value.</summary>
    private const double Pole = 90D;

    /// <summary>Numeric reference value.</summary>
    private const int Longitude = 2;

    /// <summary>Numeric reference value.</summary>
    private const double Tolerance = 0.000001;

    /// <summary>Checks references, axis orders and round trips.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task References()
    {
        foreach (var axes in new[]
        {
            (false, false),
            (false, true),
            (true, false),
            (true, true),
        })
        {
            var (sourceNorth, targetNorth) = axes;
            var p = CoordinateTransform.Transform(sourceNorth ? Latitude : Longitude, sourceNorth ? Longitude : Latitude, Geographic, Mercator, sourceNorth, targetNorth);
            await Assert.That(Math.Abs((targetNorth ? p.Second : p.First) - ExpectedEast) < Tolerance).IsTrue();
            await Assert.That(Math.Abs((targetNorth ? p.First : p.Second) - ExpectedNorth) < Tolerance).IsTrue();
            var q = CoordinateTransform.Transform(p.First, p.Second, Mercator, Geographic, targetNorth, sourceNorth);
            await Assert.That(Math.Abs(q.First - (sourceNorth ? Latitude : Longitude)) < Tolerance).IsTrue();
            await Assert.That(Math.Abs(q.Second - (sourceNorth ? Longitude : Latitude)) < Tolerance).IsTrue();
        }

        await Assert.That(CoordinateTransform.Transform(0, 0, Geographic, Mercator, false, false)).IsEqualTo((0D, 0D));
        await Assert.That(CoordinateTransform.Transform(Longitude, Latitude, Geographic, Geographic, false, true)).IsEqualTo(((double)Latitude, (double)Longitude));
        await Assert.That(CoordinateTransform.Transform(Longitude, Latitude, Mercator, Mercator, false, false)).IsEqualTo(((double)Longitude, (double)Latitude));
    }

    /// <summary>Rejects invalid identifiers and coordinate domains.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var p in new[]
        {
            (double.NaN, 0D, Geographic, Mercator),
            (0D, double.PositiveInfinity, Geographic, Mercator),
            (InvalidLongitude, 0D, Geographic, Mercator),
            (0D, Pole, Geographic, Mercator),
            (0D, -Pole, Geographic, Mercator),
            (double.MaxValue, 0D, Mercator, Geographic),
            (0D, double.MaxValue, Mercator, Geographic),
            (0D, 0D, 0, Mercator),
            (0D, 0D, Geographic, 0),
        })
        {
            await Assert.That(() => CoordinateTransform.Transform(p.Item1, p.Item2, p.Item3, p.Item4, false, false)).Throws<ArgumentOutOfRangeException>();
        }
    }
}
