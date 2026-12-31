// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the managed WGS 84 projection catalog.</summary>
public sealed class Wgs84ProjectionTests
{
    /// <summary>WGS 84 geographic code.</summary>
    private const int Geographic = 4326;

    /// <summary>Web Mercator code.</summary>
    private const int WebMercator = 3857;

    /// <summary>World Mercator code.</summary>
    private const int WorldMercator = 3395;

    /// <summary>Northern UTM zone for the Paris reference.</summary>
    private const int NorthZone = 32_631;

    /// <summary>Southern UTM zone for the Sydney reference.</summary>
    private const int SouthZone = 32_756;

    /// <summary>Projection reference tolerance.</summary>
    private const double MetreTolerance = 0.001;

    /// <summary>Inverse reference tolerance.</summary>
    private const double DegreeTolerance = 1e-8;

    /// <summary>Expected projection at the equatorial central meridian.</summary>
    private const double CentralEasting = 500_000;

    /// <summary>Checks projected reference coordinates and both inverse conversions.</summary>
    /// <param name="target">Projected coordinate system.</param>
    /// <param name="longitude">Longitude in degrees.</param>
    /// <param name="latitude">Latitude in degrees.</param>
    /// <param name="east">Expected easting in metres.</param>
    /// <param name="north">Expected northing in metres.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(WorldMercator, 2.0, 45.0, 222_638.981_586_547, 5_591_295.918_553_39)]
    [Arguments(NorthZone, 2.2945, 48.8584, 448_252.001_375, 5_411_954.909_947)]
    [Arguments(SouthZone, 151.2093, -33.8688, 334_368.633_648, 6_250_948.345_385)]
    [Arguments(32_601, -177.0, 0.0, CentralEasting, 0.0)]
    [Arguments(32_760, 177.0, 0.0, CentralEasting, 10_000_000.0)]
    public async Task ProjectedReferences(int target, double longitude, double latitude, double east, double north)
    {
        var projected = CoordinateTransform.Transform(longitude, latitude, Geographic, target, false, false);
        await Assert.That(Math.Abs(projected.First - east)).IsLessThan(MetreTolerance);
        await Assert.That(Math.Abs(projected.Second - north)).IsLessThan(MetreTolerance);
        var restored = CoordinateTransform.Transform(east, north, target, Geographic, false, true);
        await Assert.That(Math.Abs(restored.First - latitude)).IsLessThan(DegreeTolerance);
        await Assert.That(Math.Abs(restored.Second - longitude)).IsLessThan(DegreeTolerance);
        var web = CoordinateTransform.Transform(projected.First, projected.Second, target, WebMercator, false, false);
        var fromWeb = CoordinateTransform.Transform(web.First, web.Second, WebMercator, target, false, false);
        await Assert.That(Math.Abs(fromWeb.First - east)).IsLessThan(MetreTolerance);
        await Assert.That(Math.Abs(fromWeb.Second - north)).IsLessThan(MetreTolerance);
        await Assert.That(CoordinateTransform.Transform(east, north, target, target, false, false)).IsEqualTo((east, north));
    }

    /// <summary>Rejects unsupported systems, wrong zones and invalid projected coordinates.</summary>
    /// <param name="east">Source east ordinate.</param>
    /// <param name="north">Source north ordinate.</param>
    /// <param name="source">Source identifier.</param>
    /// <param name="target">Target identifier.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0.0, 0.0, Geographic, 27_700)]
    [Arguments(0.0, 0.0, Geographic, 32_600)]
    [Arguments(0.0, 0.0, Geographic, 32_761)]
    [Arguments(7.0, 45.0, Geographic, NorthZone)]
    [Arguments(3.0, -1.0, Geographic, NorthZone)]
    [Arguments(3.0, 85.0, Geographic, NorthZone)]
    [Arguments(-1.0, 0.0, NorthZone, Geographic)]
    [Arguments(1_000_001.0, 0.0, NorthZone, Geographic)]
    [Arguments(CentralEasting, -1.0, NorthZone, Geographic)]
    [Arguments(CentralEasting, 10_000_001.0, NorthZone, Geographic)]
    [Arguments(0.0, 0.0, NorthZone, Geographic)]
    [Arguments(0.0, double.MaxValue, WorldMercator, Geographic)]
    [Arguments(0.0, double.MaxValue, WebMercator, WorldMercator)]
    public async Task RejectsUnsupportedConversions(double east, double north, int source, int target) =>
        await Assert.That(() => CoordinateTransform.Transform(east, north, source, target, false, false)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Validates identifiers during evaluation even when the geometry is empty.</summary>
    /// <param name="identifier">Unsupported identifier.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("EPSG:27700")]
    [Arguments("WGS84:4326")]
    [Arguments("EPSG:04326")]
    [Arguments("EPSG:abcde")]
    [Arguments("EPSG:32761")]
    public async Task RejectsUnsupportedSqlIdentifiers(string identifier)
    {
        var geometry = WktGeometry.Parse("POINT EMPTY", default);
        var project = SqlSpatialTransform.Bind<int>("ST_Transform", [_ => geometry, static _ => "EPSG:4326", _ => identifier]);
        await Assert.That(() => project(0)).Throws<FormatException>();
    }

    /// <summary>Accepts a five-digit UTM identifier and retains extra ordinates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ProjectsUtmSqlGeometry()
    {
        var geometry = WktGeometry.Parse("POINT ZM (3 0 7 8)", default);
        var project = SqlSpatialTransform.Bind<int>("ST_Transform", [_ => geometry, static _ => "EPSG:4326", static _ => "EPSG:32631"]);
        var projected = (ManagedGeometry)project(0)!;
        await Assert.That(WktGeometry.Format(projected, default)).IsEqualTo("POINT ZM (500000 0 7 8)");
    }
}
