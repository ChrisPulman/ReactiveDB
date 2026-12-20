// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks managed bounds and envelope behavior.</summary>
public sealed class SqlSpatialBoundsTests
{
    /// <summary>The minimum X function name.</summary>
    private const string MinimumXName = "ST_XMIN";

    /// <summary>The maximum X function name.</summary>
    private const string MaximumXName = "ST_XMAX";

    /// <summary>The minimum Y function name.</summary>
    private const string MinimumYName = "ST_YMIN";

    /// <summary>The maximum Y function name.</summary>
    private const string MaximumYName = "ST_YMAX";

    /// <summary>The envelope function name.</summary>
    private const string EnvelopeName = "ST_ENVELOPE";

    /// <summary>The planar point text.</summary>
    private const string PointText = "POINT (2 3)";

    /// <summary>The expected minimum X.</summary>
    private const double MinimumX = -3.0;

    /// <summary>The expected maximum X.</summary>
    private const double MaximumX = 5.0;

    /// <summary>The expected minimum Y.</summary>
    private const double MinimumY = -2.0;

    /// <summary>The expected maximum Y.</summary>
    private const double MaximumY = 8.0;

    /// <summary>The point X ordinate.</summary>
    private const double PointX = 2.0;

    /// <summary>The point Y ordinate.</summary>
    private const double PointY = 3.0;

    /// <summary>The nested point X ordinate.</summary>
    private const double NestedX = 7.0;

    /// <summary>Checks bounds for every supported geometry kind and coordinate layout.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundsAcrossKinds()
    {
        foreach (var text in new[]
        {
            "LINESTRING (-3 8,5 -2,1 3)",
            "POLYGON ((-3 -2,5 -2,5 8,-3 8,-3 -2),(0 0,1 0,1 1,0 0))",
            "MULTIPOINT ((-3 8),(5 -2))",
            "MULTILINESTRING ((-3 8,5 -2),EMPTY)",
            "MULTIPOLYGON (((-3 -2,5 -2,5 8,-3 -2)))",
            "GEOMETRYCOLLECTION (POINT EMPTY,GEOMETRYCOLLECTION (LINESTRING EMPTY,POINT (-3 8)),POINT (5 -2))",
            "LINESTRING Z (-3 8 100,5 -2 -100)",
            "LINESTRING M (-3 8 100,5 -2 -100)",
            "LINESTRING ZM (-3 8 100 200,5 -2 -100 -200)",
        })
        {
            var geometry = WktGeometry.Parse(text, CancellationToken.None);
            await Assert.That(Evaluate("st_xmin", geometry)).IsEqualTo(MinimumX);
            await Assert.That(Evaluate(MaximumXName, geometry)).IsEqualTo(MaximumX);
            await Assert.That(Evaluate(MinimumYName, geometry)).IsEqualTo(MinimumY);
            await Assert.That(Evaluate(MaximumYName, geometry)).IsEqualTo(MaximumY);
            await Assert.That(EnvelopeText(geometry)).IsEqualTo("POLYGON ((-3 -2, 5 -2, 5 8, -3 8, -3 -2))");
        }
    }

    /// <summary>Checks empty and nested empty geometries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyBounds()
    {
        foreach (var text in new[]
        {
            "POINT EMPTY", "LINESTRING EMPTY", "POLYGON EMPTY", "MULTIPOINT EMPTY", "MULTILINESTRING EMPTY", "MULTIPOLYGON EMPTY",
            "GEOMETRYCOLLECTION EMPTY", "GEOMETRYCOLLECTION (POINT EMPTY,GEOMETRYCOLLECTION (POLYGON EMPTY))",
        })
        {
            var geometry = WktGeometry.Parse(text, CancellationToken.None);
            foreach (var name in new[] { MinimumXName, MaximumXName, MinimumYName, MaximumYName })
            {
                await Assert.That(Evaluate(name, geometry)).IsNull();
            }

            await Assert.That(EnvelopeText(geometry)).IsEqualTo("POINT EMPTY");
        }
    }

    /// <summary>Checks coincident, zero-width, zero-height, and extreme bounds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DegenerateBounds()
    {
        foreach (var (input, expected) in new[]
        {
            ("POINT ZM (2 3 4 5)", PointText),
            ("LINESTRING (2 3,2 3)", PointText),
            ("LINESTRING (2 3,2 5)", "POLYGON ((2 3, 2 3, 2 5, 2 5, 2 3))"),
            ("LINESTRING (2 3,4 3)", "POLYGON ((2 3, 4 3, 4 3, 2 3, 2 3))"),
        })
        {
            await Assert.That(EnvelopeText(WktGeometry.Parse(input, CancellationToken.None))).IsEqualTo(expected);
        }

        var point = WktGeometry.Parse(PointText, CancellationToken.None);
        await Assert.That(Evaluate(MinimumXName, point)).IsEqualTo(PointX);
        await Assert.That(Evaluate(MaximumXName, point)).IsEqualTo(PointX);
        await Assert.That(Evaluate(MinimumYName, point)).IsEqualTo(PointY);
        await Assert.That(Evaluate(MaximumYName, point)).IsEqualTo(PointY);
        var extremes = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [new(double.MinValue, double.MaxValue, 0, 0), new(double.MaxValue, double.MinValue, 0, 0)], []);
        var envelope = (ManagedGeometry)Evaluate(EnvelopeName, extremes)!;
        await Assert.That(envelope.Children[0].Coordinates[0].X).IsEqualTo(double.MinValue);
        await Assert.That(envelope.Children[0].Coordinates[2].Y).IsEqualTo(double.MaxValue);
    }

    /// <summary>Checks binding validation, SQL null propagation and row evaluation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindingContract()
    {
        await Assert.That(static () => SqlSpatialBounds.Bind<object>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialBounds.Bind<object>(MinimumXName, null!)).Throws<ArgumentNullException>();
        await Assert.That(SqlSpatialBounds.Bind<object>("unknown", [])).IsNull();
        await Assert.That(static () => SqlSpatialBounds.Bind<object>(MinimumXName, [])).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialBounds.Bind<object>(MinimumXName, [null!])).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialBounds.Bind<object>(MinimumXName, [static _ => null, static _ => null])).Throws<FormatException>();
        foreach (var name in new[] { EnvelopeName, MinimumXName, MaximumXName, MinimumYName, MaximumYName })
        {
            await Assert.That(Evaluate(name, null)).IsNull();
            await Assert.That(() => Evaluate(name, "POINT (1 2)")).Throws<FormatException>();
        }

        var bound = SqlSpatialBounds.Bind<ManagedGeometry>(MinimumXName, [static row => row])!;
        await Assert.That(bound(WktGeometry.Parse("POINT (7 8)", CancellationToken.None))).IsEqualTo(NestedX);
    }

    /// <summary>Checks invalid components and nonfinite planar coordinates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidGeometry()
    {
        var invalid = new ManagedGeometry((GeometryKind)int.MaxValue, GeometryDimension.XY, [], []);
        await Assert.That(() => Evaluate(MinimumXName, invalid)).Throws<FormatException>();
        var collection = new ManagedGeometry(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [null!]);
        await Assert.That(() => Evaluate(MinimumXName, collection)).Throws<FormatException>();
        foreach (var position in new[] { new GeometryCoordinate(double.NaN, 0, 0, 0), new(0, double.PositiveInfinity, 0, 0), new(double.NegativeInfinity, 0, 0, 0) })
        {
            var point = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [position], []);
            await Assert.That(() => Evaluate(MinimumXName, point)).Throws<FormatException>();
        }
    }

    /// <summary>Checks traversal limits and deep collections without recursive stack growth.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TraversalBudget()
    {
        const int depth = 10_000;
        const int budget = 1_000_000;
        var nested = WktGeometry.Parse("POINT (7 8)", CancellationToken.None);
        for (var index = 0; index < depth; index++)
        {
            nested = new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [nested]);
        }

        await Assert.That(Evaluate(MinimumXName, nested)).IsEqualTo(NestedX);
        var coordinates = new GeometryCoordinate[budget];
        var excessive = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [.. coordinates], []);
        await Assert.That(() => Evaluate(MinimumXName, excessive)).Throws<FormatException>();
        var boundary = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, coordinates.AsSpan(1).ToArray().ToImmutableArray(), []);
        await Assert.That(Evaluate(MinimumXName, boundary)).IsEqualTo(0.0);
        var combined = new ManagedGeometry(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [boundary]);
        await Assert.That(() => Evaluate(MinimumXName, combined)).Throws<FormatException>();
        var components = new ManagedGeometry[budget];
        var wide = new ManagedGeometry(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [.. components]);
        await Assert.That(() => Evaluate(MinimumXName, wide)).Throws<FormatException>();
    }

    /// <summary>Evaluates a constant geometry operand.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="value">Operand.</param>
    /// <returns>The scalar result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Evaluate(string name, object? value) => SqlSpatialBounds.Bind<object>(name, [_ => value])!(new());

    /// <summary>Formats an evaluated envelope.</summary>
    /// <param name="geometry">Input geometry.</param>
    /// <returns>The envelope WKT.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string EnvelopeText(ManagedGeometry geometry) => WktGeometry.Format((ManagedGeometry)Evaluate(EnvelopeName, geometry)!, CancellationToken.None);
}
