// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent centroid fixtures covering dimensions and degeneracies.</summary>
public sealed class SqlSpatialCentroidTests
{
    /// <summary>Normalized function name.</summary>
    private const string FunctionName = "ST_CENTROID";

    /// <summary>Absolute comparison tolerance.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>Evaluates a geometry against an independently derived centroid.</summary>
    /// <param name="text">Geometry text.</param>
    /// <param name="x">Expected horizontal ordinate.</param>
    /// <param name="y">Expected vertical ordinate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("POINT(2 3)", 2D, 3D)]
    [Arguments("POINT ZM(2 3 8 9)", 2D, 3D)]
    [Arguments("MULTIPOINT((0 0),(2 4),(4 8))", 2D, 4D)]
    [Arguments("LINESTRING(0 0,2 0,2 6)", 1.75, 2.25)]
    [Arguments("LINESTRING(2 3,2 3)", 2D, 3D)]
    [Arguments("MULTILINESTRING((0 0,2 0),(0 2,6 2))", 2.5, 1.5)]
    [Arguments("POLYGON((0 0,6 0,0 6,0 0))", 2D, 2D)]
    [Arguments("POLYGON((0 0,0 6,6 0,0 0))", 2D, 2D)]
    [Arguments("POLYGON((0 0,2 0,4 0,0 0))", 2D, 0D)]
    [Arguments("POLYGON((2 3,2 3,2 3,2 3))", 2D, 3D)]
    [Arguments("POLYGON((0 0,6 0,6 6,0 6,0 0),(0 0,0 3,3 3,3 0,0 0))", 3.5, 3.5)]
    [Arguments("POLYGON((0 0,6 0,6 6,0 6,0 0),(0 0,3 0,3 3,0 3,0 0))", 3.5, 3.5)]
    [Arguments("MULTIPOLYGON(((0 0,2 0,2 2,0 2,0 0)),((4 0,6 0,6 2,4 2,4 0)))", 3D, 1D)]
    [Arguments("GEOMETRYCOLLECTION(POINT(100 100),LINESTRING(0 0,4 0))", 2D, 0D)]
    [Arguments("GEOMETRYCOLLECTION(POINT(100 100),LINESTRING(80 80,90 90),POLYGON((0 0,6 0,0 6,0 0)))", 2D, 2D)]
    [Arguments("GEOMETRYCOLLECTION(POLYGON EMPTY,GEOMETRYCOLLECTION(POINT(2 3)))", 2D, 3D)]
    [Arguments("GEOMETRYCOLLECTION(POLYGON((0 0,0 0,0 0,0 0)),LINESTRING(0 2,4 2),POINT(99 99))", 2D, 2D)]
    [Arguments("MULTIPOINT((1000000000000000 1000000000000000),(1000000000000002 1000000000000004))", 1000000000000001D, 1000000000000002D)]
    [Arguments(
        "POLYGON((1000000000000000 1000000000000000,1000000000000006 1000000000000000,1000000000000000 1000000000000006,1000000000000000 1000000000000000))",
        1000000000000002D,
        1000000000000002D)]
    public async Task Centroids(string text, double x, double y)
    {
        var geometry = WktGeometry.Parse(text, CancellationToken.None);
        var operation = SqlSpatialCentroid.Bind<ManagedGeometry>("st_centroid", [static row => row])!;
        var result = (ManagedGeometry)operation(geometry)!;
        await Assert.That(result.Kind).IsEqualTo(GeometryKind.Point);
        await Assert.That(result.Dimension).IsEqualTo(GeometryDimension.XY);
        await Assert.That(Math.Abs(result.Coordinates[0].X - x)).IsLessThanOrEqualTo(Tolerance);
        await Assert.That(Math.Abs(result.Coordinates[0].Y - y)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Empty collections and components produce empty points.</summary>
    /// <param name="text">Empty geometry.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("POINT EMPTY")]
    [Arguments("LINESTRING EMPTY")]
    [Arguments("POLYGON EMPTY")]
    [Arguments("MULTIPOINT EMPTY")]
    [Arguments("MULTILINESTRING EMPTY")]
    [Arguments("MULTIPOLYGON EMPTY")]
    [Arguments("GEOMETRYCOLLECTION EMPTY")]
    [Arguments("GEOMETRYCOLLECTION(POINT EMPTY,LINESTRING EMPTY,POLYGON EMPTY)")]
    public async Task Empties(string text)
    {
        var operation = SqlSpatialCentroid.Bind<string>(FunctionName, [static row => WktGeometry.Parse(row, CancellationToken.None)])!;
        var result = (ManagedGeometry)operation(text)!;
        await Assert.That(result.IsEmpty).IsTrue();
        await Assert.That(result.Kind).IsEqualTo(GeometryKind.Point);
    }

    /// <summary>Binding rejects malformed calls and propagates SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArgumentsAndNulls()
    {
        await Assert.That(SqlSpatialCentroid.Bind<int>("unknown", [])).IsNull();
        await Assert.That(static () => SqlSpatialCentroid.Bind<int>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialCentroid.Bind<int>(FunctionName, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialCentroid.Bind<int>(FunctionName, [])).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialCentroid.Bind<int>(FunctionName, [null!])).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialCentroid.Bind<int>(FunctionName, [static row => row, static row => row])).Throws<FormatException>();
        var operation = SqlSpatialCentroid.Bind<object?>(FunctionName, [static row => row])!;
        await Assert.That(operation(null)).IsNull();
        await Assert.That(() => operation("POINT(0 0)")).Throws<FormatException>();
        await Assert.That(() => operation(new ManagedGeometry((GeometryKind)int.MaxValue, GeometryDimension.XY, [], []))).Throws<ArgumentException>();
        await Assert.That(() => operation(new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [new(double.NaN, 0, 0, 0)], []))).Throws<ArgumentException>();
        await Assert.That(() => operation(new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [new(0, double.PositiveInfinity, 0, 0)], []))).Throws<ArgumentException>();
        await Assert.That(() => operation(WktGeometry.Parse("LINESTRING(-1e308 0,1e308 0)", CancellationToken.None))).Throws<OverflowException>();
        var emptyRing = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [], []);
        var emptyPolygon = new ManagedGeometry(GeometryKind.Polygon, GeometryDimension.XY, [], [emptyRing]);
        await Assert.That(((ManagedGeometry)operation(emptyPolygon)!).IsEmpty).IsTrue();
    }
}
