// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vertex selection, recursive counts and binding validation.</summary>
public sealed class SqlSpatialVerticesTests
{
    /// <summary>The indexed function name.</summary>
    private const string PointName = "ST_POINTN";

    /// <summary>The start function name.</summary>
    private const string StartName = "ST_STARTPOINT";

    /// <summary>The end function name.</summary>
    private const string EndName = "ST_ENDPOINT";

    /// <summary>The first point fixture.</summary>
    private const string FirstPoint = "POINT (1 2)";

    /// <summary>The second vertex position and ordinate fixture.</summary>
    private const int Second = 2;

    /// <summary>The second vertex from the end.</summary>
    private const int BackSecond = -2;

    /// <summary>The index immediately below the valid range.</summary>
    private const long Below = -3L;

    /// <summary>The index immediately above the valid range.</summary>
    private const long Above = 3L;

    /// <summary>The two-vertex count.</summary>
    private const uint PairCount = 2U;

    /// <summary>The multiline vertex count.</summary>
    private const uint MultiCount = 4U;

    /// <summary>The two-ring polygon count.</summary>
    private const uint RingCount = 8U;

    /// <summary>The nested collection count.</summary>
    private const uint CollectionCount = 11U;

    /// <summary>A fractional invalid index.</summary>
    private const double Fraction = 1.5;

    /// <summary>Checks one-based and negative indices preserve every coordinate layout.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Vertices()
    {
        foreach (var (line, first, last) in new[]
        {
            ("LINESTRING (1 2,5 6)", FirstPoint, "POINT (5 6)"),
            ("LINESTRING Z (1 2 3,5 6 7)", "POINT Z (1 2 3)", "POINT Z (5 6 7)"),
            ("LINESTRING M (1 2 4,5 6 8)", "POINT M (1 2 4)", "POINT M (5 6 8)"),
            ("LINESTRING ZM (1 2 3 4,5 6 7 8)", "POINT ZM (1 2 3 4)", "POINT ZM (5 6 7 8)"),
        })
        {
            var geometry = Parse(line);
            await Assert.That(Text(Evaluate("st_startpoint", geometry))).IsEqualTo(first);
            await Assert.That(Text(Evaluate(EndName, geometry))).IsEqualTo(last);
            foreach (var (index, expected) in new[] { (1, first), (Second, last), (-1, last), (BackSecond, first) })
            {
                await Assert.That(Text(Evaluate("st_pointn", geometry, index))).IsEqualTo(expected);
                await Assert.That(Text(Evaluate(PointName, geometry, (long)index))).IsEqualTo(expected);
            }

            foreach (var index in new[] { 0L, Below, Above, long.MinValue, long.MaxValue })
            {
                await Assert.That(Evaluate(PointName, geometry, index)).IsNull();
            }
        }
    }

    /// <summary>Checks empty and non-line access and total counts of rings and collections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Shapes()
    {
        foreach (var (text, count) in new[]
        {
            ("POINT EMPTY", 0U),
            ("LINESTRING EMPTY", 0U),
            ("POLYGON EMPTY", 0U),
            ("MULTIPOINT EMPTY", 0U),
            ("MULTILINESTRING EMPTY", 0U),
            ("MULTIPOLYGON EMPTY", 0U),
            ("GEOMETRYCOLLECTION EMPTY", 0U),
            (FirstPoint, 1U),
            ("LINESTRING (1 2,3 4)", PairCount),
            ("POLYGON ((0 0,9 0,9 9,0 0),(1 1,2 1,2 2,1 1))", RingCount),
            ("MULTIPOINT ((1 2),(3 4))", PairCount),
            ("MULTILINESTRING ((1 2,3 4),(5 6,7 8))", MultiCount),
            ("MULTIPOLYGON (((0 0,9 0,9 9,0 0),(1 1,2 1,2 2,1 1)))", RingCount),
            ("GEOMETRYCOLLECTION (POINT (1 2),GEOMETRYCOLLECTION (LINESTRING (1 2,3 4),POLYGON ((0 0,9 0,9 9,0 0),(1 1,2 1,2 2,1 1))))", CollectionCount),
        })
        {
            var geometry = Parse(text);
            await Assert.That(Evaluate("ST_NPOINTS", geometry)).IsEqualTo(count);
            await Assert.That(Evaluate("ST_NUMPOINTS", geometry)).IsEqualTo(count);
            if (geometry.Kind == GeometryKind.LineString && !geometry.IsEmpty)
            {
                continue;
            }

            await Assert.That(Evaluate(StartName, geometry)).IsNull();
            await Assert.That(Evaluate(EndName, geometry)).IsNull();
            await Assert.That(Evaluate(PointName, geometry, 1)).IsNull();
        }

        var single = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new GeometryCoordinate(1, Second, 0, 0)], []);
        await Assert.That(Text(Evaluate(PointName, single, -1))).IsEqualTo(FirstPoint);
        await Assert.That(Text(Evaluate(StartName, single))).IsEqualTo(FirstPoint);
    }

    /// <summary>Checks invalid binding inputs, SQL nulls and operand validation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        await Assert.That(SqlSpatialVertices.Bind<int>("unknown", [])).IsNull();
        await Assert.That(static () => SqlSpatialVertices.Bind<int>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialVertices.Bind<int>(PointName, null!)).Throws<ArgumentNullException>();
        foreach (var name in new[] { PointName, StartName, EndName, "ST_NPOINTS", "ST_NUMPOINTS" })
        {
            await Assert.That(() => SqlSpatialVertices.Bind<int>(name, [])).Throws<FormatException>();
            await Assert.That(() => SqlSpatialVertices.Bind<int>(name, [static _ => null, static _ => null, static _ => null])).Throws<FormatException>();
            var arguments = name == PointName ? new List<Func<int, object?>> { null!, static _ => 1 } : [null!];
            await Assert.That(() => SqlSpatialVertices.Bind(name, arguments)).Throws<FormatException>();
            await Assert.That(Evaluate(name, null, 1)).IsNull();
            await Assert.That(() => Evaluate(name, "text", 1)).Throws<FormatException>();
        }

        var line = Parse("LINESTRING (1 2,3 4)");
        await Assert.That(Evaluate(PointName, line)).IsNull();
        await Assert.That(Evaluate(PointName, null)).IsNull();
        await Assert.That(() => Evaluate(PointName, line, "1")).Throws<FormatException>();
        await Assert.That(() => Evaluate(PointName, line, Fraction)).Throws<FormatException>();
        await Assert.That(() => Evaluate(PointName, line, true)).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialVertices.Bind<int>(PointName, [static _ => null, null!])).Throws<FormatException>();
    }

    /// <summary>Parses a WKT fixture.</summary>
    /// <param name="text">The fixture text.</param>
    /// <returns>The geometry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ManagedGeometry Parse(string text) => WktGeometry.Parse(text, CancellationToken.None);

    /// <summary>Formats an extracted point.</summary>
    /// <param name="value">The point.</param>
    /// <returns>Its WKT representation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(object? value) => WktGeometry.Format((ManagedGeometry)value!, CancellationToken.None);

    /// <summary>Evaluates a scalar over constant operands.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="value">The geometry operand.</param>
    /// <param name="index">The optional index fixture.</param>
    /// <returns>The scalar result.</returns>
    private static object? Evaluate(string name, object? value, object? index = null)
    {
        List<Func<int, object?>> arguments = [_ => value];
        if (name.Equals(PointName, StringComparison.OrdinalIgnoreCase))
        {
            arguments.Add(_ => index);
        }

        return SqlSpatialVertices.Bind(name, arguments)!(0);
    }
}
