// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises standard binary geometry interchange.</summary>
public sealed class WkbGeometryTests
{
    /// <summary>Invalid layout fixture.</summary>
    private const GeometryDimension InvalidDimension = (GeometryDimension)4;

    /// <summary>Fixture value 2.</summary>
    private const int Value2 = 2;

    /// <summary>Fixture value 3.</summary>
    private const int Value3 = 3;

    /// <summary>Fixture value 4.</summary>
    private const int Value4 = 4;

    /// <summary>Fixture value 5.</summary>
    private const int Value5 = 5;

    /// <summary>Fixture value 6.</summary>
    private const int Value6 = 6;

    /// <summary>Fixture value 7.</summary>
    private const int Value7 = 7;

    /// <summary>Fixture value 8.</summary>
    private const int Value8 = 8;

    /// <summary>Fixture value 16.</summary>
    private const int Value16 = 16;

    /// <summary>Fixture value 66.</summary>
    private const int Value66 = 66;

    /// <summary>Fixture value 1024.</summary>
    private const int Value1024 = 1024;

    /// <summary>Round trips every kind, layout, order and empty shape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrips()
    {
        foreach (var dimension in Enum.GetValues<GeometryDimension>())
        {
            foreach (var little in new[] { false, true })
            {
                ManagedGeometry point = new(GeometryKind.Point, dimension, [new(1, Value2, Value3, Value4)], []);
                ManagedGeometry line = new(GeometryKind.LineString, dimension, [new(1, Value2, Value3, Value4), new(Value5, Value6, Value7, Value8)], []);
                ManagedGeometry ring = new(GeometryKind.LineString, dimension, [new(0, 0, 0, 0), new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 0, 0)], []);
                ManagedGeometry polygon = new(GeometryKind.Polygon, dimension, [], [ring]);
                ManagedGeometry[] shapes = [point, line, polygon,
                    new(GeometryKind.MultiPoint, dimension, [], [point]),
                    new(GeometryKind.MultiLineString, dimension, [], [line]),
                    new(GeometryKind.MultiPolygon, dimension, [], [polygon]),
                    new(GeometryKind.GeometryCollection, dimension, [], [point, line, polygon])];
                foreach (var shape in shapes)
                {
                    var bytes = WkbGeometry.Write(shape, little, CancellationToken.None);
                    var parsed = WkbGeometry.Parse(bytes, CancellationToken.None);
                    await Assert.That(Convert.ToHexString(WkbGeometry.Write(parsed, little, CancellationToken.None))).IsEqualTo(Convert.ToHexString(bytes));
                    ManagedGeometry empty = new(shape.Kind, dimension, [], []);
                    await Assert.That(WkbGeometry.Parse(WkbGeometry.Write(empty, little, CancellationToken.None), CancellationToken.None).IsEmpty).IsTrue();
                    for (var length = 0; length < bytes.Length; length++)
                    {
                        var truncated = bytes[..length];
                        await Assert.That(() => WkbGeometry.Parse(truncated, CancellationToken.None)).Throws<FormatException>();
                    }
                }
            }
        }
    }

    /// <summary>Rejects empty and unclosed rings supplied by external binary producers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMalformedBinaryRings()
    {
        const string polygon = "010300000001000000";
        var empty = Convert.FromHexString(polygon + "00000000");
        const int sevenZeroDoubles = 112;
        var open = Convert.FromHexString(polygon + "04000000" + new string('0', sevenZeroDoubles) + "000000000000F03F");
        await Assert.That(() => WkbGeometry.Parse(empty, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => WkbGeometry.Parse(open, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects malformed model graphs and excessive nesting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidModels()
    {
        ManagedGeometry point = new(GeometryKind.Point, GeometryDimension.XY, [new(0, 0, 0, 0)], []);
        ManagedGeometry line = new(GeometryKind.LineString, GeometryDimension.XY, [new(0, 0, 0, 0)], []);
        ManagedGeometry[] invalid =
        [
            new((GeometryKind)(-1), GeometryDimension.XY, [], []),
            new(GeometryKind.Point, InvalidDimension, [], []),
            new(GeometryKind.Point, GeometryDimension.XY, [], [point]),
            new(GeometryKind.Point, GeometryDimension.XY, [new(0, 0, 0, 0), new(1, 1, 0, 0)], []),
            new(GeometryKind.GeometryCollection, GeometryDimension.XY, [new(0, 0, 0, 0)], []),
            new(GeometryKind.Point, GeometryDimension.XY, [new(double.NaN, 1, 0, 0)], []),
            new(GeometryKind.Polygon, GeometryDimension.XY, [], [new(GeometryKind.LineString, GeometryDimension.XY, [default, default, default, new(1, 0, 0, 0)], [])]),
            new(GeometryKind.Polygon, GeometryDimension.XY, [], [point]),
            new(GeometryKind.Polygon, GeometryDimension.XY, [], [line]),
            new(GeometryKind.MultiPoint, GeometryDimension.XY, [], [line]),
            new(GeometryKind.MultiPoint, GeometryDimension.XYZ, [], [point]),
            line,
        ];
        foreach (var geometry in invalid)
        {
            await Assert.That(() => WkbGeometry.Write(geometry, false, CancellationToken.None)).Throws<FormatException>();
        }

        var nested = point;
        for (var depth = 0; depth < Value66; depth++)
        {
            nested = new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [nested]);
        }

        await Assert.That(() => WkbGeometry.Write(nested, true, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => WkbGeometry.Parse(new byte[(Value16 * Value1024 * Value1024) + 1], CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Checks bounded output and default model arrays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OutputBounds()
    {
        const int coordinateCount = 1_048_577;
        const int childCount = 1_864_135;
        ManagedGeometry line = new(GeometryKind.LineString, GeometryDimension.XY, default, default);
        await Assert.That(line.IsEmpty).IsTrue();
        ManagedGeometry collection = new(GeometryKind.GeometryCollection, GeometryDimension.XY, [], [.. Enumerable.Repeat(line, childCount)]);
        await Assert.That(() => WkbGeometry.Write(collection, true, CancellationToken.None)).Throws<FormatException>();
        ManagedGeometry large = new(GeometryKind.LineString, GeometryDimension.XY, [.. Enumerable.Repeat(new GeometryCoordinate(0, 0, 0, 0), coordinateCount)], []);
        await Assert.That(() => WkbGeometry.Write(large, true, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Checks cancellation and invalid headers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalid()
    {
        await Assert.That(static () => WkbGeometry.Parse(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => WkbGeometry.Write(null!, true, CancellationToken.None)).Throws<ArgumentNullException>();
        foreach (var hex in new[]
        {
            "0201000000",
            "0100000000",
            "0108000000",
            "01FFFFFFFF",
            "0102000000FFFFFFFF",
            "0101000000000000000000F07F0000000000000000",
            "01020000000100000000000000000000000000000000000000",
        })
        {
            await Assert.That(() => WkbGeometry.Parse(Convert.FromHexString(hex), CancellationToken.None)).Throws<FormatException>();
        }

        ManagedGeometry empty = new(GeometryKind.Point, GeometryDimension.XY, [], []);
        var bytes = WkbGeometry.Write(empty, true, CancellationToken.None);
        await Assert.That(() => WkbGeometry.Parse([.. bytes, 0], CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => WkbGeometry.Parse(bytes, new(true))).Throws<OperationCanceledException>();
        await Assert.That(() => WkbGeometry.Write(empty, true, new(true))).Throws<OperationCanceledException>();
    }
}
