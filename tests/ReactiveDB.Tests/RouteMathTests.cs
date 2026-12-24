// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks planar route measurements and coordinate interpolation at numeric boundaries.</summary>
public sealed class RouteMathTests
{
    /// <summary>Checks that a large representable distance does not overflow while squaring its components.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Distance_LargeRepresentableComponents_ReturnsFiniteDistance()
    {
        var start = new GeometryCoordinate(0, 0, 0, 0);
        var end = new GeometryCoordinate(1e308, 1e308, 0, 0);

        var distance = RouteMath.Distance(start, end);

        await Assert.That(double.IsFinite(distance)).IsTrue();
        await Assert.That(distance).IsGreaterThan(1e308);
    }

    /// <summary>Checks that a distance that cannot be represented is rejected.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Distance_OverflowingDifference_ThrowsFormatException()
    {
        var start = new GeometryCoordinate(-double.MaxValue, 0, 0, 0);
        var end = new GeometryCoordinate(double.MaxValue, 0, 0, 0);

        await Assert.That(() => RouteMath.Distance(start, end)).Throws<FormatException>();
    }

    /// <summary>Checks that individually finite segments cannot overflow the total length.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Length_OverflowingSumOfFiniteSegments_ThrowsFormatException()
    {
        var origin = new GeometryCoordinate(0, 0, 0, 0);
        var far = new GeometryCoordinate(1e308, 0, 0, 0);
        var line = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [origin, far, origin], []);

        await Assert.That(RouteMath.Distance(origin, far)).IsEqualTo(1e308);
        await Assert.That(() => RouteMath.Length(line)).Throws<FormatException>();
        var point = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [origin], []);
        await Assert.That(() => RouteLocation.Locate(line, point)).Throws<FormatException>();
    }

    /// <summary>Checks endpoints are returned unchanged even if the other position contains non-finite ordinates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Interpolate_EndpointFractions_ReturnsExactEndpoint()
    {
        var start = new GeometryCoordinate(1, 0, 1, 0);
        var end = new GeometryCoordinate(double.PositiveInfinity, double.NaN, double.NegativeInfinity, double.NaN);

        await Assert.That(RouteMath.Interpolate(start, end, 0)).IsEqualTo(start);
        await Assert.That(RouteMath.Interpolate(end, start, 1)).IsEqualTo(start);
    }

    /// <summary>Checks opposite extreme ordinates can be interpolated without overflowing their differences.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Interpolate_OppositeExtremeOrdinates_ReturnsFiniteMidpoint()
    {
        var start = new GeometryCoordinate(-double.MaxValue, double.MaxValue, -double.MaxValue, double.MaxValue);
        var end = new GeometryCoordinate(double.MaxValue, -double.MaxValue, double.MaxValue, -double.MaxValue);

        const double half = 0.5;
        var midpoint = RouteMath.Interpolate(start, end, half);

        await Assert.That(midpoint).IsEqualTo(new(0, 0, 0, 0));
    }
}
