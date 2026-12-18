// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies explicit shape projection.</summary>
public sealed class SqlSpatialTransformTests
{
    /// <summary>Geographic identifier.</summary>
    private const string Geographic = "EPSG:4326";

    /// <summary>Projected identifier.</summary>
    private const string Mercator = "EPSG:3857";

    /// <summary>Function name.</summary>
    private const string Function = "ST_TRANSFORM";

    /// <summary>Latitude reference.</summary>
    private const double Latitude = 49;

    /// <summary>Comparison tolerance.</summary>
    private const double Tolerance = 0.000001;

    /// <summary>Elevation reference.</summary>
    private const double Elevation = 7;

    /// <summary>Measure reference.</summary>
    private const double Measure = 8;

    /// <summary>Too few arguments.</summary>
    private const int Pair = 2;

    /// <summary>Too many arguments.</summary>
    private const int Excess = 5;

    /// <summary>Checks nested geometry and axis orders.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Shapes()
    {
        foreach (var text in new[]
        {
            "POINT ZM (2 49 7 8)",
            "LINESTRING (0 0,2 49)",
            "POLYGON ((0 0,2 0,2 2,0 0),(0 0,1 0,1 1,0 0))",
            "MULTIPOINT ((0 0),(2 49))",
            "MULTILINESTRING ((0 0,2 49))",
            "MULTIPOLYGON (((0 0,2 0,2 2,0 0)))",
            "GEOMETRYCOLLECTION (POINT (0 0),POINT EMPTY)",
            "POINT EMPTY",
        })
        {
            var geometry = WktGeometry.Parse(text, default);
            var projected = (ManagedGeometry)Evaluate(geometry, Geographic, Mercator)!;
            var restored = (ManagedGeometry)Evaluate(projected, Mercator, Geographic, true)!;
            await Assert.That(restored.Kind).IsEqualTo(geometry.Kind);
            await Assert.That(restored.Dimension).IsEqualTo(geometry.Dimension);
            await Assert.That(restored.Children.Length).IsEqualTo(geometry.Children.Length);
            await Assert.That(restored.IsEmpty).IsEqualTo(geometry.IsEmpty);
        }

        var point = WktGeometry.Parse("POINT ZM (2 49 7 8)", default);
        var authority = WktGeometry.Parse("POINT ZM (49 2 7 8)", default);
        var normal = (ManagedGeometry)Evaluate(point, Geographic, Mercator)!;
        var swapped = (ManagedGeometry)Evaluate(authority, Geographic, Mercator, false)!;
        await Assert.That(swapped.Coordinates[0]).IsEqualTo(normal.Coordinates[0]);
        var back = (ManagedGeometry)Evaluate(normal, Mercator, Geographic, false)!;
        await Assert.That(Math.Abs(back.Coordinates[0].X - Latitude) < Tolerance).IsTrue();
        await Assert.That(back.Coordinates[0].Z).IsEqualTo(Elevation);
        await Assert.That(back.Coordinates[0].M).IsEqualTo(Measure);
    }

    /// <summary>Checks validation and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => SqlSpatialTransform.Bind<int>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialTransform.Bind<int>(Function, null!)).Throws<ArgumentNullException>();
        foreach (var count in new[] { 0, Pair, Excess })
        {
            await Assert.That(() => SqlSpatialTransform.Bind(Function, Readers(new object?[count]))).Throws<FormatException>();
        }

        await Assert.That(static () => SqlSpatialTransform.Bind<int>("OTHER", [])).Throws<FormatException>();
        var point = WktGeometry.Parse("POINT (0 0)", default);
        foreach (var values in new object?[][] { [null, Geographic, Mercator], [point, null, Mercator], [point, Geographic, null], [point, Geographic, Mercator, null] })
        {
            await Assert.That(Evaluate(values)).IsNull();
        }

        foreach (var values in new object?[][] { [0, Geographic, Mercator], [point, Geographic, Mercator, 1], [point, "bad", Mercator], [point, Geographic, "bad"] })
        {
            await Assert.That(() => Evaluate(values)).Throws<FormatException>();
        }

        await Assert.That(static () => Evaluate(WktGeometry.Parse("POINT (0 90)", default), Geographic, Mercator)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Evaluates constant arguments.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Evaluate(params object?[] values) => SqlSpatialTransform.Bind(Function, Readers(values))(0);

    /// <summary>Creates constant readers.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Readers.</returns>
    private static List<Func<int, object?>> Readers(object?[] values)
    {
        var readers = new List<Func<int, object?>>();
        foreach (var value in values)
        {
            readers.Add(_ => value);
        }

        return readers;
    }
}
