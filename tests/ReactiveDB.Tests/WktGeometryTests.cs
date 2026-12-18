// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks geometry text contracts.</summary>
public sealed class WktGeometryTests
{
    /// <summary>Round trips canonical text.</summary>
    /// <param name="text">Canonical text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("POINT (1 2)")]
    [Arguments("POINT Z (1 2 3)")]
    [Arguments("POINT M (1 2 3)")]
    [Arguments("POINT ZM (1 2 3 4)")]
    [Arguments("LINESTRING (1 2, 3 4)")]
    [Arguments("POLYGON ((0 0, 0 1, 1 1, 0 0))")]
    [Arguments("MULTIPOINT ((1 2), EMPTY)")]
    [Arguments("MULTILINESTRING ((1 2, 3 4), EMPTY)")]
    [Arguments("MULTIPOLYGON (((0 0, 0 1, 1 1, 0 0)))")]
    [Arguments("GEOMETRYCOLLECTION (POINT (1 2), LINESTRING EMPTY)")]
    [Arguments("POINT Z EMPTY")]
    public async Task RoundTrip(string text)
    {
        var geometry = WktGeometry.Parse(text, CancellationToken.None);
        await Assert.That(WktGeometry.Format(geometry, CancellationToken.None)).IsEqualTo(text);
    }

    /// <summary>Rejects malformed text.</summary>
    /// <param name="text">Malformed input.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("POINT")]
    [Arguments("BOGUS EMPTY")]
    [Arguments("POINT Q (1 2)")]
    [Arguments("POINT (1)")]
    [Arguments("POINT (NaN 2)")]
    [Arguments("POINT (1e999 2)")]
    [Arguments("POINT (1 2, 3 4)")]
    [Arguments("LINESTRING (1 2)")]
    [Arguments("POLYGON ((0 0, 1 1, 0 0))")]
    [Arguments("POLYGON ((0 0, 0 1, 1 1, 2 2))")]
    [Arguments("POINT (1 2) trailing")]
    [Arguments("POINT UNKNOWN")]
    [Arguments("POINT ZQ (1 2)")]
    [Arguments("POINT (1 2")]
    public async Task Invalid(string text) =>
        await Assert.That(() => WktGeometry.Parse(text, CancellationToken.None)).Throws<FormatException>();

    /// <summary>Checks shorthand point lists.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Shorthand()
    {
        var value = WktGeometry.Parse("multipoint(1 2,3 4)", CancellationToken.None);
        await Assert.That(WktGeometry.Format(value, CancellationToken.None)).IsEqualTo("MULTIPOINT ((1 2), (3 4))");
        var empty = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, default, default);
        await Assert.That(empty.IsEmpty).IsTrue();
    }

    /// <summary>Accepts compact and lowercase dimension tags.</summary>
    /// <param name="text">Input text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("POINTZ (1 2 3)")]
    [Arguments("POINTM (1 2 3)")]
    [Arguments("POINTZM (1 2 3 4)")]
    [Arguments("point z (1 2 3)")]
    [Arguments("point m (1 2 3)")]
    public async Task Dimensions(string text)
    {
        var geometry = WktGeometry.Parse(text, CancellationToken.None);
        await Assert.That(geometry.Coordinates.Length).IsEqualTo(1);
    }

    /// <summary>Checks depth limits and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Limits()
    {
        const int ExcessiveDepth = 66;
        var text = "POINT EMPTY";
        for (var i = 0; i < ExcessiveDepth; i++)
        {
            text = $"GEOMETRYCOLLECTION ({text})";
        }

        await Assert.That(() => WktGeometry.Parse(text, CancellationToken.None)).Throws<FormatException>();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => WktGeometry.Parse("POINT EMPTY", source.Token)).Throws<OperationCanceledException>();
        await Assert.That(static () => WktGeometry.Parse(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => WktGeometry.Format(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }
}
