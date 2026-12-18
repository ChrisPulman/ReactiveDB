// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact planar surface point relationships.</summary>
public sealed class GeometryPointPredicatesTests
{
    /// <summary>Defines a test coordinate.</summary>
    private const int SquareUpper = 10;

    /// <summary>Defines a test coordinate.</summary>
    private const int HoleUpper = 7;

    /// <summary>Defines a test coordinate.</summary>
    private const int TriangleGridUpper = 6;

    /// <summary>Defines a test coordinate.</summary>
    private const int Midpoint = 5;

    /// <summary>Defines a test coordinate.</summary>
    private const int HoleLower = 3;

    /// <summary>Defines a test coordinate.</summary>
    private const int Two = 2;

    /// <summary>Defines a test coordinate.</summary>
    private const int GridUpper = 11;

    /// <summary>Compares rectangle classification to independent inequalities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RectangleDifferential()
    {
        var ring = new ManagedGeometry(
            GeometryKind.LineString,
            GeometryDimension.XY,
            [new(0, 0, 0, 0), new(SquareUpper, 0, 0, 0), new(SquareUpper, SquareUpper, 0, 0), new(0, SquareUpper, 0, 0), new(0, 0, 0, 0)],
        []);
        var polygon = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [ring]);
        for (var x = -1; x <= GridUpper; x++)
        {
            for (var y = -1; y <= GridUpper; y++)
            {
                var point = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [new(x, y, 0, 0)], []);
                await Assert.That(GeometryPointPredicates.Contains(polygon, point)).IsEqualTo(x is > 0 and < SquareUpper && y is > 0 and < SquareUpper);
                await Assert.That(GeometryPointPredicates.Intersects(polygon, point)).IsEqualTo(x is >= 0 and <= SquareUpper && y is >= 0 and <= SquareUpper);
            }
        }
    }

    /// <summary>Checks holes, components, invalid positions, and adjacent binary values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HolesAndPrecision()
    {
        var shell = Ring(0, SquareUpper);
        var hole = Ring(HoleLower, HoleUpper);
        var polygon = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [shell, hole]);
        var multi = new ManagedGeometry(GeometryKind.MultiPolygon, GeometryDimension.XY, [], [polygon]);
        await Assert.That(GeometryPointPredicates.Contains(multi, Point(1, 1))).IsTrue();
        await Assert.That(GeometryPointPredicates.Contains(multi, Point(Midpoint, Midpoint))).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(multi, Point(HoleLower, Midpoint))).IsFalse();
        await Assert.That(GeometryPointPredicates.Intersects(multi, Point(HoleLower, Midpoint))).IsTrue();
        await Assert.That(GeometryPointPredicates.Contains(polygon, Point(double.Epsilon, 1))).IsTrue();
        await Assert.That(GeometryPointPredicates.Intersects(polygon, Point(-double.Epsilon, 1))).IsFalse();
        await Assert.That(GeometryPointPredicates.Intersects(polygon, Point(double.NaN, 1))).IsFalse();
        await Assert.That(GeometryPointPredicates.Intersects(polygon, Point(double.PositiveInfinity, 1))).IsFalse();
    }

    /// <summary>Rejects empty, malformed, and degenerate geometry inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        var point = Point(1, 1);
        await Assert.That(() => GeometryPointPredicates.Contains(null!, point)).Throws<ArgumentNullException>();
        await Assert.That(() => GeometryPointPredicates.Contains(point, null!)).Throws<ArgumentNullException>();
        var empty = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, default, default);
        await Assert.That(empty.IsEmpty).IsTrue();
        await Assert.That(point.IsEmpty).IsFalse();
        await Assert.That(new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [Ring(0, SquareUpper)]).IsEmpty).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(Ring(0, SquareUpper), point)).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(new(GeometryKind.Polygon, GeometryDimension.XY, [], []), point)).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(new(GeometryKind.MultiPolygon, GeometryDimension.XY, [], []), point)).IsFalse();
        var polygon = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [Ring(0, SquareUpper)]);
        await Assert.That(GeometryPointPredicates.Contains(polygon, empty)).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(polygon, polygon)).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(polygon, Point(1, double.NaN))).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(polygon, Point(1, double.PositiveInfinity))).IsFalse();
        foreach (var ring in new[]
        {
            empty,
            new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [], []),
            new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(1, 1, 0, 0), new(Two, Two, 0, 0), new(HoleLower, HoleLower, 0, 0)], []),
            Ring(0, 0),
            Ring(double.NaN, SquareUpper),
            new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(Two, Two, 0, 0), new(1, 1, 0, 0), new(0, 0, 0, 0)], []),
        })
        {
            await Assert.That(GeometryPointPredicates.Intersects(new(GeometryKind.Polygon, GeometryDimension.XY, [], [ring]), point)).IsFalse();
        }
    }

    /// <summary>Compares triangle classification to independent half planes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TriangleDifferential()
    {
        var ring = new ManagedGeometry(
            GeometryKind.LineString,
            GeometryDimension.XY,
            [new(-Midpoint, -Midpoint, 0, 0), new(Midpoint, -Midpoint, 0, 0), new(-Midpoint, Midpoint, 0, 0), new(-Midpoint, -Midpoint, 0, 0)],
        []);
        var polygon = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [ring]);
        for (var x = -TriangleGridUpper; x <= TriangleGridUpper; x++)
        {
            for (var y = -TriangleGridUpper; y <= TriangleGridUpper; y++)
            {
                await Assert.That(GeometryPointPredicates.Contains(polygon, Point(x, y))).IsEqualTo(x > -Midpoint && y > -Midpoint && x + y < 0);
                await Assert.That(GeometryPointPredicates.Intersects(polygon, Point(x, y))).IsEqualTo(x >= -Midpoint && y >= -Midpoint && x + y <= 0);
            }
        }
    }

    /// <summary>Checks integral bounds and exact fallback scales.</summary>
    /// <param name="lower">The rectangle minimum.</param>
    /// <param name="upper">The rectangle maximum.</param>
    /// <param name="middle">The interior query ordinate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1_099_511_627_776D, 1_099_511_627_776D, 0D)]
    [Arguments(-1_099_511_627_777D, 1_099_511_627_777D, 0D)]
    [Arguments(-1e300, 1e300, 0D)]
    [Arguments(0D, 0.5D, 0.25D)]
    [Arguments(-double.Epsilon, double.Epsilon, 0D)]
    public async Task ExactArithmeticDomains(double lower, double upper, double middle)
    {
        var surface = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [Ring(lower, upper)]);
        const double fraction = 0.5;
        var degenerate = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0), new(fraction, fraction, 0, 0), new(1, 1, 0, 0), new(0, 0, 0, 0)], []);
        await Assert.That(GeometryPointPredicates.Intersects(new(GeometryKind.Polygon, GeometryDimension.XY, [], [degenerate]), Point(fraction, fraction))).IsFalse();
        await Assert.That(GeometryPointPredicates.Contains(surface, Point(middle, middle))).IsTrue();
        await Assert.That(GeometryPointPredicates.Contains(surface, Point(lower, middle))).IsFalse();
        await Assert.That(GeometryPointPredicates.Intersects(surface, Point(lower, middle))).IsTrue();
        await Assert.That(GeometryPointPredicates.Intersects(surface, Point(Math.BitDecrement(lower), middle))).IsFalse();
    }

    /// <summary>Creates a square ring.</summary>
    /// <param name="lower">The lower bound.</param>
    /// <param name="upper">The upper bound.</param>
    /// <returns>The square ring.</returns>
    private static ManagedGeometry Ring(double lower, double upper) => new(
        GeometryKind.LineString,
        GeometryDimension.XY,
        [new(lower, lower, 0, 0), new(upper, lower, 0, 0), new(upper, upper, 0, 0), new(lower, upper, 0, 0), new(lower, lower, 0, 0)],
        []);

    /// <summary>Creates a position.</summary>
    /// <param name="x">The horizontal ordinate.</param>
    /// <param name="y">The vertical ordinate.</param>
    /// <returns>The point geometry.</returns>
    private static ManagedGeometry Point(double x, double y) => new(GeometryKind.Point, GeometryDimension.XY, [new(x, y, 0, 0)], []);
}
