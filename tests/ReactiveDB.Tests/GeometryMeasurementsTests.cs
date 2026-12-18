// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent planar fixtures for managed geometry measurements.</summary>
public sealed class GeometryMeasurementsTests
{
    /// <summary>Numeric fixture value 48.</summary>
    private const int HolePerimeter = 48;

    /// <summary>Numeric fixture value 5.</summary>
    private const int Five = 5;

    /// <summary>Numeric fixture value 96.</summary>
    private const int HoledArea = 96;

    /// <summary>Numeric fixture value 4.</summary>
    private const int Four = 4;

    /// <summary>Numeric fixture value 21.</summary>
    private const int PentagonArea = 21;

    /// <summary>Numeric fixture value 6.</summary>
    private const int Six = 6;

    /// <summary>Numeric fixture value 12.</summary>
    private const int Twelve = 12;

    /// <summary>Numeric fixture value 200.</summary>
    private const int PointMeasure = 200;

    /// <summary>Numeric fixture value 1e-12.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Numeric fixture value 3.</summary>
    private const int Three = 3;

    /// <summary>Numeric fixture value 2.</summary>
    private const int Two = 2;

    /// <summary>Numeric fixture value 100.</summary>
    private const int PointElevation = 100;

    /// <summary>Numeric fixture value 10.</summary>
    private const int Ten = 10;

    /// <summary>Numeric fixture value 13.</summary>
    private const int Thirteen = 13;

    /// <summary>An invalid shape discriminator.</summary>
    private const GeometryKind InvalidKind = (GeometryKind)99;

    /// <summary>Verifies analytic rectangle fixtures with translations and reversed orientation.</summary>
    /// <param name="offset">Coordinate translation.</param>
    /// <param name="width">Rectangle width.</param>
    /// <param name="height">Rectangle height.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0.0, 4.0, 3.0)]
    [Arguments(1e12, 4.0, 3.0)]
    [Arguments(-1e12, 8.0, 2.0)]
    [Arguments(0.0, 1e150, 1e150)]
    public async Task RectangleFixtures(double offset, double width, double height)
    {
        var ring = Path((offset, offset), (offset + width, offset), (offset + width, offset + height), (offset, offset + height), (offset, offset));
        var polygon = Shape(GeometryKind.Polygon, ring);
        await Assert.That(GeometryMeasurements.Area(polygon, CancellationToken.None)).IsEqualTo(width * height);
        await Assert.That(GeometryMeasurements.Perimeter(polygon, CancellationToken.None)).IsEqualTo(Two * (width + height));
        await Assert.That(GeometryMeasurements.Length(polygon, CancellationToken.None)).IsEqualTo(0);
        var reversedCoordinates = System.Collections.Immutable.ImmutableArray.CreateBuilder<GeometryCoordinate>(ring.Coordinates.Length);
        for (var index = ring.Coordinates.Length - 1; index >= 0; index--)
        {
            reversedCoordinates.Add(ring.Coordinates[index]);
        }

        var reversed = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, reversedCoordinates.MoveToImmutable(), []);
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, reversed), CancellationToken.None)).IsEqualTo(width * height);
    }

    /// <summary>Verifies holes, component aggregation, points, degeneracies, and empty kinds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollectionsAndHoles()
    {
        var outer = Path((0, 0), (Ten, 0), (Ten, Ten), (0, Ten), (0, 0));
        var hole = Path((1, 1), (Three, 1), (Three, Three), (1, Three), (1, 1));
        var polygon = Shape(GeometryKind.Polygon, outer, hole);
        var line = Path((0, 0), (Three, Four), (Three, Four));
        var point = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XYZM, [new(1, Two, PointElevation, PointMeasure)], []);
        await Assert.That(point.Dimension).IsEqualTo(GeometryDimension.XYZM);
        await Assert.That(point.IsEmpty).IsFalse();
        var collection = Shape(GeometryKind.GeometryCollection, Shape(GeometryKind.MultiPolygon, polygon), Shape(GeometryKind.MultiLineString, line), Shape(GeometryKind.MultiPoint, point));
        await Assert.That(collection.IsEmpty).IsFalse();
        await Assert.That(new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, default, default).IsEmpty).IsTrue();
        await Assert.That(GeometryMeasurements.Area(collection, CancellationToken.None)).IsEqualTo(HoledArea);
        await Assert.That(GeometryMeasurements.Length(collection, CancellationToken.None)).IsEqualTo(Five);
        await Assert.That(GeometryMeasurements.Perimeter(collection, CancellationToken.None)).IsEqualTo(HolePerimeter);
        foreach (var kind in Enum.GetValues<GeometryKind>())
        {
            var empty = Shape(kind);
            await Assert.That(empty.IsEmpty).IsTrue();
            await Assert.That(GeometryMeasurements.Area(empty, CancellationToken.None)).IsEqualTo(0);
            await Assert.That(GeometryMeasurements.Length(empty, CancellationToken.None)).IsEqualTo(0);
            await Assert.That(GeometryMeasurements.Perimeter(empty, CancellationToken.None)).IsEqualTo(0);
        }

        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path()), CancellationToken.None)).IsEqualTo(0);
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path((0, 0), (0, 1), (0, Two))), CancellationToken.None)).IsEqualTo(0);
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path((0, 0), (1, 0), (Two, 0))), CancellationToken.None)).IsEqualTo(0);
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path((0, 0))), CancellationToken.None)).IsEqualTo(0);
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path((0, 0), (1, 1), (Two, Two))), CancellationToken.None)).IsEqualTo(0);
    }

    /// <summary>Rejects invalid inputs and overflow and observes cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailureBoundaries()
    {
        await Assert.That(static () => GeometryMeasurements.Area(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => GeometryMeasurements.Area(Shape(InvalidKind), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(static () => GeometryMeasurements.Area(Path((double.NaN, 0)), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(static () => GeometryMeasurements.Area(Path((0, double.PositiveInfinity)), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(static () => GeometryMeasurements.Length(Path((-double.MaxValue, 0), (double.MaxValue, 0)), CancellationToken.None)).Throws<OverflowException>();
        await Assert.That(static () => GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path((0, 0), (1e308, 0), (0, 1e308))), CancellationToken.None)).Throws<OverflowException>();
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, Path((-double.MaxValue, 0), (double.MaxValue, 0), (0, 1))), CancellationToken.None)).IsEqualTo(double.MaxValue);
        await Assert.That(static () => GeometryMeasurements.Length(Shape(GeometryKind.Point), new(true))).Throws<OperationCanceledException>();
        await Assert.That(static () => GeometryMeasurements.Area(Shape(GeometryKind.GeometryCollection, (ManagedGeometry)null!), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => GeometryMeasurements.Length(Path((0, 0), (1e308, 0), (0, 0)), CancellationToken.None)).Throws<OverflowException>();
        await Assert.That(GeometryMeasurements.Length(Path((0, 0), (1e300, 1e300)), CancellationToken.None)).IsEqualTo(double.Hypot(1e300, 1e300));
    }

    /// <summary>Checks independent triangle and pentagon reference fixtures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericReferenceFixtures()
    {
        var triangle = Shape(GeometryKind.Polygon, Path((0, 0), (Three, 0), (0, Four), (0, 0)));
        await Assert.That(GeometryMeasurements.Area(triangle, CancellationToken.None)).IsEqualTo(Six);
        await Assert.That(GeometryMeasurements.Perimeter(triangle, CancellationToken.None)).IsEqualTo(Twelve);
        var pentagon = Shape(GeometryKind.Polygon, Path((0, 0), (Four, 0), (Five, Three), (Two, Five), (-1, Three), (0, 0)));
        await Assert.That(GeometryMeasurements.Area(pentagon, CancellationToken.None)).IsEqualTo(PentagonArea);
        await Assert.That(Math.Abs(GeometryMeasurements.Perimeter(pentagon, CancellationToken.None) - (Four + (Two * Math.Sqrt(Ten)) + (Two * Math.Sqrt(Thirteen))))).IsLessThan(Tolerance);
    }

    /// <summary>Compares many-vertex translated polygons against independent decimal shoelace arithmetic.</summary>
    /// <param name="offset">Coordinate translation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0.0)]
    [Arguments(1e12)]
    [Arguments(-1e12)]
    public async Task DecimalDifferentialFixture(double offset)
    {
        const int Radius = 16;
        var positions = new List<(double X, double Y)>();
        for (var x = -Radius; x <= Radius; x++)
        {
            positions.Add((offset + x, offset + (x * x)));
        }

        positions.Add(positions[0]);
        var ring = Path([.. positions]);
        var twiceArea = 0M;
        for (var index = 1; index < positions.Count; index++)
        {
            var previous = positions[index - 1];
            var current = positions[index];
            twiceArea += ((decimal)previous.X * (decimal)current.Y) - ((decimal)current.X * (decimal)previous.Y);
        }

        var reference = (double)(Math.Abs(twiceArea) / Two);
        await Assert.That(GeometryMeasurements.Area(Shape(GeometryKind.Polygon, ring), CancellationToken.None)).IsEqualTo(reference);
        var elevatedLine = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XYZM, [new(0, 0, 0, 0), new(Three, Four, 1e100, -1e100)], []);
        await Assert.That(GeometryMeasurements.Length(elevatedLine, CancellationToken.None)).IsEqualTo(Five);
    }

    /// <summary>Creates a path fixture.</summary>
    /// <param name="positions">Planar positions.</param>
    /// <returns>The path.</returns>
    private static ManagedGeometry Path(params (double X, double Y)[] positions)
    {
        var coordinates = System.Collections.Immutable.ImmutableArray.CreateBuilder<GeometryCoordinate>(positions.Length);
        foreach (var position in positions)
        {
            coordinates.Add(new(position.X, position.Y, 0, 0));
        }

        return new(GeometryKind.LineString, GeometryDimension.XY, coordinates.MoveToImmutable(), []);
    }

    /// <summary>Creates a composite or empty fixture.</summary>
    /// <param name="kind">The shape kind.</param>
    /// <param name="children">The components.</param>
    /// <returns>The shape.</returns>
    private static ManagedGeometry Shape(GeometryKind kind, params ManagedGeometry[] children) => new(kind, GeometryDimension.XY, [], [.. children]);
}
