// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks geometry interchange and rejection of malformed input.</summary>
public sealed class GeometryGeoJsonCodecTests
{
    /// <summary>Checks all geometry families, elevation, holes and foreign members.</summary>
    /// <param name="json">The geometry object.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("""{"type":"Point","coordinates":[]}""")]
    [Arguments("""{"type":"Point","coordinates":[1,2]}""")]
    [Arguments("""{"coordinates":[1,2,3],"type":"Point","foreign":true}""")]
    [Arguments("""{"type":"LineString","coordinates":[]}""")]
    [Arguments("""{"type":"LineString","coordinates":[[1,2],[3,4]]}""")]
    [Arguments("""{"type":"LineString","coordinates":[[1,2,3],[3,4,5]]}""")]
    [Arguments("""{"type":"Polygon","coordinates":[[[0,0],[4,0],[4,4],[0,0]],[[1,1],[2,1],[2,2],[1,1]]]}""")]
    [Arguments("""{"type":"MultiPoint","coordinates":[[1,2],[3,4]]}""")]
    [Arguments("""{"type":"MultiLineString","coordinates":[[[1,2],[3,4]]]}""")]
    [Arguments("""{"type":"MultiPolygon","coordinates":[[[[0,0],[1,0],[1,1],[0,0]]]]}""")]
    [Arguments("""{"type":"GeometryCollection","geometries":[{"type":"Point","coordinates":[1,2]},{"type":"GeometryCollection","geometries":[]}]}""")]
    public async Task RoundTrip(string json)
    {
        var geometry = GeometryGeoJsonCodec.Parse(json, CancellationToken.None);
        var serialized = GeometryGeoJsonCodec.Serialize(geometry, CancellationToken.None);
        var restored = GeometryGeoJsonCodec.Parse(serialized, CancellationToken.None);
        await Assert.That(restored.Kind).IsEqualTo(geometry.Kind);
        await Assert.That(GeometryGeoJsonCodec.Serialize(restored, CancellationToken.None)).IsEqualTo(serialized);
    }

    /// <summary>Checks invalid shapes fail before entering the geometry model.</summary>
    /// <param name="json">Invalid geometry text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("{}")]
    [Arguments("""{"type":"99","coordinates":[]}""")]
    [Arguments("""{"type":"0","coordinates":[]}""")]
    [Arguments("""{"type":"Bad"}""")]
    [Arguments("""{"type":"Point","coordinates":null}""")]
    [Arguments("""{"type":"Point","coordinates":[1]}""")]
    [Arguments("""{"type":"Point","coordinates":[1,2,3,4]}""")]
    [Arguments("""{"type":"Point","coordinates":[1e999,2]}""")]
    [Arguments("""{"type":"Point","coordinates":[1,1e999]}""")]
    [Arguments("""{"type":"Point","coordinates":[1,2,1e999]}""")]
    [Arguments("""{"type":"LineString","coordinates":[[1,2]]}""")]
    [Arguments("""{"type":"LineString","coordinates":[[1,2],[1,2,3]]}""")]
    [Arguments("""{"type":"Polygon","coordinates":[[[0,0],[1,0],[1,1],[2,2]]]}""")]
    [Arguments("""{"type":"MultiPoint","coordinates":[[1,2],[1,2,3]]}""")]
    [Arguments("""{"type":"Point","coordinates":[]} {}""")]
    public async Task Malformed(string json) =>
        await Assert.That(() => GeometryGeoJsonCodec.Parse(json, CancellationToken.None)).Throws<FormatException>();

    /// <summary>Checks empty components, layout errors and document bounds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Limits()
    {
        const int maximumBytes = 16 * 1024 * 1024;
        await Assert.That(static () => GeometryGeoJsonCodec.Parse(new(' ', maximumBytes + 1), CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Parse("{", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Parse("""{"type":"Point"}""", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Parse("""{"type":null}""", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Parse("""{"type":"Point","coordinates":["bad",2]}""", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Parse("""{"type":"Polygon","coordinates":[[[0,0],[0,0]]]}""", CancellationToken.None)).Throws<FormatException>();
        var empty = GeometryGeoJsonCodec.Parse("""{"type":"Polygon","coordinates":[[]]}""", CancellationToken.None);
        await Assert.That(empty.Children.Length).IsEqualTo(1);
        var emptyMulti = GeometryGeoJsonCodec.Parse("""{"type":"MultiPoint","coordinates":[]}""", CancellationToken.None);
        await Assert.That(emptyMulti.Children.IsEmpty).IsTrue();
        var elevated = GeometryGeoJsonCodec.Parse("""{"type":"Polygon","coordinates":[[[0,0,1],[1,0,1],[1,1,1],[0,0,1]]]}""", CancellationToken.None);
        await Assert.That(GeometryGeoJsonCodec.Serialize(elevated, CancellationToken.None)).Contains("[0,0,1]");
    }

    /// <summary>Checks output bounds and measured positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OutputLimits()
    {
        const int oversizedPositions = 400_000;
        var coordinates = Enumerable.Repeat(
            new GeometryCoordinate(double.MaxValue, double.MaxValue, 0, 0),
            oversizedPositions).ToImmutableArray();
        var line = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, coordinates, []);
        await Assert.That(() => GeometryGeoJsonCodec.Serialize(line, CancellationToken.None)).Throws<FormatException>();
        var measured = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XYZM, [], []);
        await Assert.That(() => GeometryGeoJsonCodec.Serialize(measured, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Checks cancellation and null argument guards.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Guards()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => GeometryGeoJsonCodec.Parse("{}", source.Token)).Throws<OperationCanceledException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Parse(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => GeometryGeoJsonCodec.Serialize(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        var point = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, default, default);
        await Assert.That(() => GeometryGeoJsonCodec.Serialize(point, source.Token)).Throws<OperationCanceledException>();
        var measured = new ManagedGeometry(GeometryKind.Point, GeometryDimension.XYM, [], []);
        await Assert.That(() => GeometryGeoJsonCodec.Serialize(measured, CancellationToken.None)).Throws<FormatException>();
    }
}
