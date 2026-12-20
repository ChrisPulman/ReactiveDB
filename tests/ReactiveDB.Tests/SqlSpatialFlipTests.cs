// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks spatial coordinate transformations.</summary>
public sealed class SqlSpatialFlipTests
{
    /// <summary>Empty point fixture.</summary>
    private const string EmptyPoint = "POINT EMPTY";

    /// <summary>Empty polygon collection fixture.</summary>
    private const string EmptyPolygon = "MULTIPOLYGON EMPTY";

    /// <summary>Reversal function name.</summary>
    private const string ReverseName = "ST_REVERSE";

    /// <summary>Checks exact results and involution across geometry shapes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Transformations()
    {
        foreach (var (input, flipped, reversed) in new[]
        {
            ("POINT ZM (1 2 3 4)", "POINT ZM (2 1 3 4)", "POINT ZM (1 2 3 4)"),
            ("LINESTRING M (1 2 3, 4 5 6)", "LINESTRING M (2 1 3, 5 4 6)", "LINESTRING M (4 5 6, 1 2 3)"),
            ("POLYGON ((0 0, 4 0, 4 4, 0 0), (1 1, 2 1, 2 2, 1 1))", "POLYGON ((0 0, 0 4, 4 4, 0 0), (1 1, 1 2, 2 2, 1 1))", "POLYGON ((0 0, 4 4, 4 0, 0 0), (1 1, 2 2, 2 1, 1 1))"),
            ("GEOMETRYCOLLECTION (POINT (1 2), LINESTRING (3 4, 5 6))", "GEOMETRYCOLLECTION (POINT (2 1), LINESTRING (4 3, 6 5))", "GEOMETRYCOLLECTION (POINT (1 2), LINESTRING (5 6, 3 4))"),
            (EmptyPoint, EmptyPoint, EmptyPoint),
            (EmptyPolygon, EmptyPolygon, EmptyPolygon),
        })
        {
            var geometry = WktGeometry.Parse(input, CancellationToken.None);
            foreach (var (name, expected) in new[] { ("st_flipcoordinates", flipped), ("st_reverse", reversed) })
            {
                var operation = SqlSpatialFlip.Bind<object>(name, [_ => geometry])!;
                var result = (ManagedGeometry)operation(new())!;
                await Assert.That(WktGeometry.Format(result, CancellationToken.None)).IsEqualTo(expected);
                var twice = SqlSpatialFlip.Bind<object>(name, [_ => result])!(new());
                await Assert.That(WktGeometry.Format((ManagedGeometry)twice!, CancellationToken.None)).IsEqualTo(input);
            }
        }
    }

    /// <summary>Checks argument and operand validation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        await Assert.That(SqlSpatialFlip.Bind<object>("unknown", [])).IsNull();
        await Assert.That(static () => SqlSpatialFlip.Bind<object>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialFlip.Bind<object>(ReverseName, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialFlip.Bind<object>(ReverseName, [])).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialFlip.Bind<object>(ReverseName, [null!])).Throws<FormatException>();
        await Assert.That(static () => SqlSpatialFlip.Bind<object>(ReverseName, [static _ => null, static _ => null])).Throws<FormatException>();
        await Assert.That(SqlSpatialFlip.Bind<object>(ReverseName, [static _ => null])!(new())).IsNull();
        await Assert.That(static () => SqlSpatialFlip.Bind<object>(ReverseName, [static _ => "invalid"])!(new())).Throws<FormatException>();
    }
}
