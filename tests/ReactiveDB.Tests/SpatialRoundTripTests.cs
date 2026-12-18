// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks geometry interchange against point predicate behavior.</summary>
public sealed class SpatialRoundTripTests
{
    /// <summary>Checks translated polygon interiors, holes, edges and vertices after interchange.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PolygonWithHole_RoundTrip_PreservesPointPredicates()
    {
        const int outer = 10;
        const int holeStart = 3;
        const int holeEnd = 7;
        const int negativeShift = -200;
        const int largeShift = 999_999;
        foreach (var shift in new[] { 0, negativeShift, largeShift })
        {
            static string Position(int x, int y, int offset) => string.Create(CultureInfo.InvariantCulture, $"{offset + x} {offset + y}");
            static string Ring(int a, int b, int offset) => $"({Position(a, a, offset)}, {Position(b, a, offset)}, {Position(b, b, offset)}, {Position(a, b, offset)}, {Position(a, a, offset)})";
            var text = $"POLYGON ({Ring(0, outer, shift)}, {Ring(holeStart, holeEnd, shift)})";
            var original = WktGeometry.Parse(text, CancellationToken.None);
            var copy = GeometryGeoJsonCodec.Parse(GeometryGeoJsonCodec.Serialize(original, CancellationToken.None), CancellationToken.None);
            await Assert.That(WktGeometry.Format(copy, CancellationToken.None)).IsEqualTo(text);
            for (var x = -1; x <= outer + 1; x++)
            {
                for (var y = -1; y <= outer + 1; y++)
                {
                    var point = WktGeometry.Parse($"POINT ({Position(x, y, shift)})", CancellationToken.None);
                    bool Inside(int a, int b) => a < x && x < b && a < y && y < b;
                    bool Inclusive(int a, int b) => a <= x && x <= b && a <= y && y <= b;
                    await Assert.That(GeometryPointPredicates.Contains(copy, point)).IsEqualTo(Inside(0, outer) && !Inclusive(holeStart, holeEnd));
                    await Assert.That(GeometryPointPredicates.Intersects(copy, point)).IsEqualTo(Inclusive(0, outer) && !Inside(holeStart, holeEnd));
                }
            }
        }
    }

    /// <summary>Checks nested geometries and finite coordinate precision across both codecs.</summary>
    /// <param name="text">The source geometry.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("MULTIPOLYGON (((0 0, 10 0, 10 10, 0 0), (2 2, 3 2, 3 3, 2 2)), ((20 20, 30 20, 30 30, 20 20)))")]
    [Arguments("GEOMETRYCOLLECTION (POINT (1 2), LINESTRING (0 0, 3 4), GEOMETRYCOLLECTION (MULTIPOINT ((1 1), (2 2))))")]
    [Arguments("LINESTRING Z (1.7976931348623157E+308 4.9406564584124654E-324 -1.7976931348623157E+308, -4.9406564584124654E-324 0 0.10000000000000001)")]
    public async Task ComplexGeometry_RoundTrip_PreservesCanonicalText(string text)
    {
        var original = WktGeometry.Parse(text, CancellationToken.None);
        var canonical = WktGeometry.Format(original, CancellationToken.None);
        var json = GeometryGeoJsonCodec.Serialize(original, CancellationToken.None);
        var copy = GeometryGeoJsonCodec.Parse(json, CancellationToken.None);
        var restored = WktGeometry.Parse(WktGeometry.Format(copy, CancellationToken.None), CancellationToken.None);
        await Assert.That(WktGeometry.Format(restored, CancellationToken.None)).IsEqualTo(canonical);
        await Assert.That(GeometryGeoJsonCodec.Serialize(restored, CancellationToken.None)).IsEqualTo(json);
    }
}
