// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent published inverse-geodesic reference vectors and argument contracts.</summary>
public sealed class EllipsoidGeodesicTests
{
    /// <summary>Reference coordinate in degrees.</summary>
    private const double SampleLongitude = 12;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double SampleLatitude = 34;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double OtherLongitude = 123;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double PolarLatitude = 90;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double OppositeLongitude = 180;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double MidLatitude = 45;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double DifficultEquatorLongitude = 179.5;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double SouthernLongitude = -42;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double PoleOppositeLongitude = 15;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double CustomDepartureLongitude = 10;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double CustomDepartureLatitude = 20;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double CustomArrivalLongitude = 160;

    /// <summary>Reference coordinate in degrees.</summary>
    private const double CustomArrivalLatitude = -30;

    /// <summary>Absolute error allowed for the full-precision reference vectors, in metres.</summary>
    private const double ReferenceTolerance = 0.00001;

    /// <summary>Checks published reference vectors, reversed endpoints and longitude rotations.</summary>
    /// <param name="latitude1">First latitude.</param>
    /// <param name="longitude1">First longitude.</param>
    /// <param name="latitude2">Second latitude.</param>
    /// <param name="longitude2">Second longitude.</param>
    /// <param name="expected">Published distance in metres.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-41.32, 174.81, 40.96, -5.50, 19959679.26735382)]
    [Arguments(40.6446, -73.7797, 52.3130, 4.7725, 5863418.7459356235)]
    [Arguments(0.0, 0.0, 45.0, 0.0, 4984944.377977744)]
    [Arguments(35.60777, -139.44815, -11.17491, -69.95921, 8935244.5604818305)]
    [Arguments(55.52454, 106.05087, 77.03196, 197.18234, 4105086.1713924406)]
    [Arguments(-21.97856, 142.59065, 41.84138, 98.56635, 8394328.894657671)]
    [Arguments(-66.99028, 112.2363, -12.70631, 285.90344, 11150344.2312080241)]
    [Arguments(-17.42761, 173.34268, -15.84784, 5.93557, 16076603.1631180673)]
    [Arguments(32.84994, 48.28919, -56.28556, 202.29132, 16727068.9438164461)]
    [Arguments(6.96833, 52.74123, -7.39675, 206.17291, 17102477.2496958388)]
    [Arguments(-50.56724, -16.30485, -33.56571, -94.97412, 6455670.5118668696)]
    [Arguments(-58.93002, -8.90775, -8.91104, 133.13503, 11756066.0219864627)]
    [Arguments(-68.82867, -74.28391, -50.63005, -8.36685, 3956936.926063544)]
    [Arguments(-10.62672, -32.0898, 5.883, -134.31681, 11470869.3864563009)]
    [Arguments(-21.76221, 166.90563, 48.72884, 213.97627, 9098627.3986554915)]
    [Arguments(-19.79938, -174.47484, -11.99349, -154.35109, 2319004.8601169389)]
    [Arguments(-11.95887, -116.94513, 4.57352, 7.16501, 13834722.5801401374)]
    [Arguments(-87.85331, 85.66836, 66.48646, 16.09921, 17286615.3147144645)]
    [Arguments(1.74708, 128.32011, -11.16617, 11.87109, 12942901.1241347408)]
    [Arguments(-25.72959, -144.90758, -57.70581, -269.17879, 9413446.7452453107)]
    [Arguments(-41.22777, 122.32875, -7.57291, 130.37946, 3812686.035106021)]
    [Arguments(11.01307, 138.25278, 6.62726, 247.05981, 11911190.819018408)]
    [Arguments(-29.47124, 95.14681, -27.46601, -69.15955, 13487015.8381145492)]
    public async Task ReferenceVectors(double latitude1, double longitude1, double latitude2, double longitude2, double expected)
    {
        var ellipsoid = GeodesicEllipsoid.Wgs84;
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, longitude1, latitude1, longitude2, latitude2) - expected)).IsLessThan(ReferenceTolerance);
        var reversed = EllipsoidGeodesic.Distance(
            ellipsoid,
            longitude1: longitude2,
            latitude1: latitude2,
            longitude2: longitude1,
            latitude2: latitude1);
        await Assert.That(Math.Abs(reversed - expected)).IsLessThan(ReferenceTolerance);
        const double rotation = 720;
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, longitude1 + rotation, latitude1, longitude2 - rotation, latitude2) - expected)).IsLessThan(ReferenceTolerance);
    }

    /// <summary>Checks published difficult near-antipodal, short and polar regressions.</summary>
    /// <param name="latitude1">First latitude.</param>
    /// <param name="latitude2">Second latitude.</param>
    /// <param name="longitude2">Longitude separation.</param>
    /// <param name="expected">Published rounded distance.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(88.202499451857, -88.202499451857, 179.98102203299286, 20003898.214)]
    [Arguments(89.262080389218, -89.262080389218, 179.99220798277538, 20003925.854)]
    [Arguments(89.333123580033, -89.33312358003299, 179.99295812360148, 20003926.881)]
    [Arguments(56.320923501171, -56.320923501171, 179.66474767177288, 19993558.287)]
    [Arguments(52.784459512564, -52.78445951256399, 179.63440746494378, 19991596.095)]
    [Arguments(48.522876735459, -48.52287673545898, 179.59972045622308, 19989144.774)]
    [Arguments(36.493349428792, 36.49334942879201, 0.0000008, 0.072)]
    public async Task DifficultReferences(double latitude1, double latitude2, double longitude2, double expected)
    {
        const double roundedTolerance = 0.00051;
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(GeodesicEllipsoid.Wgs84, 0, latitude1, longitude2, latitude2) - expected)).IsLessThan(roundedTolerance);
    }

    /// <summary>Checks coincident points, meridians, poles, equators and exact antipodes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpecialCases()
    {
        var ellipsoid = GeodesicEllipsoid.Wgs84;
        const double quarterMeridian = 10001965.729312722;
        const double halfMeridian = 20003931.458625447;
        const double oneEquatorialDegree = 111319.49079327357;
        await Assert.That(EllipsoidGeodesic.Distance(ellipsoid, SampleLongitude, SampleLatitude, SampleLongitude, SampleLatitude)).IsEqualTo(0);
        await Assert.That(EllipsoidGeodesic.Distance(ellipsoid, 0, PolarLatitude, OtherLongitude, PolarLatitude)).IsEqualTo(0);
        await Assert.That(EllipsoidGeodesic.Distance(ellipsoid, 0, -PolarLatitude, -OtherLongitude, -PolarLatitude)).IsEqualTo(0);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, 0, 0, 0, PolarLatitude) - quarterMeridian)).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, OtherLongitude, -PolarLatitude, SouthernLongitude, 0) - quarterMeridian)).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, 0, PolarLatitude, PoleOppositeLongitude, -PolarLatitude) - halfMeridian)).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, 0, 0, OppositeLongitude, 0) - halfMeridian)).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, 0, MidLatitude, OppositeLongitude, -MidLatitude) - halfMeridian)).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, 0, 0, 1, 0) - oneEquatorialDegree)).IsLessThan(ReferenceTolerance);
        const double nearAntipodalEquator = 19980861.908890963;
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(ellipsoid, 0, 0, DifficultEquatorLongitude, 0) - nearAntipodalEquator)).IsLessThan(ReferenceTolerance);
        await Assert.That(EllipsoidGeodesic.Distance(ellipsoid, 0, 0, double.MaxValue, 1)).IsGreaterThan(0);
    }

    /// <summary>Checks declared models, a sphere, custom axes and the supported flattening boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredModels()
    {
        const double radius = 6_400_000;
        const double quarterTurnDivisor = 2;
        const double sixthTurnDivisor = 3;
        var sphere = new GeodesicEllipsoid(radius, 0);
        await Assert.That(sphere.SemiMajorAxis).IsEqualTo(radius);
        await Assert.That(sphere.Flattening).IsEqualTo(0);
        const double sphereSeparation = PolarLatitude;
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(sphere, 0, 0, sphereSeparation, 0) - (radius * Math.PI / quarterTurnDivisor))).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(sphere, 0, MidLatitude, PolarLatitude, MidLatitude) - (radius * Math.PI / sixthTurnDivisor))).IsLessThan(ReferenceTolerance);
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(sphere, 0, 0, OppositeLongitude, 0) - (radius * Math.PI))).IsLessThan(ReferenceTolerance);
        const double grsQuarterMeridian = 10001965.729230464;
        await Assert.That(Math.Abs(EllipsoidGeodesic.Distance(GeodesicEllipsoid.Grs80, 0, 0, 0, PolarLatitude) - grsQuarterMeridian)).IsLessThan(ReferenceTolerance);
        var custom = new GeodesicEllipsoid(radius, GeodesicEllipsoid.MaximumFlattening);
        await Assert.That(EllipsoidGeodesic.Distance(custom, CustomDepartureLongitude, CustomDepartureLatitude, CustomArrivalLongitude, CustomArrivalLatitude)).IsGreaterThan(0);
    }

    /// <summary>Rejects invalid ellipsoids and coordinates, including null and every non-finite category.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArguments()
    {
        var ellipsoid = GeodesicEllipsoid.Wgs84;
        await Assert.That(static () => EllipsoidGeodesic.Distance(null!, 0, 0, 0, 0)).Throws<ArgumentNullException>();
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1.0 })
        {
            await Assert.That(() => new GeodesicEllipsoid(value, 0)).Throws<ArgumentOutOfRangeException>();
        }

        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1.0, 1.0 })
        {
            await Assert.That(() => new GeodesicEllipsoid(1, value)).Throws<ArgumentOutOfRangeException>();
        }

        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            await Assert.That(() => EllipsoidGeodesic.Distance(ellipsoid, value, 0, 0, 0)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => EllipsoidGeodesic.Distance(ellipsoid, 0, 0, value, 0)).Throws<ArgumentOutOfRangeException>();
        }

        const double beyondPole = 91;
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -beyondPole, beyondPole })
        {
            await Assert.That(() => EllipsoidGeodesic.Distance(ellipsoid, 0, value, 0, 0)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => EllipsoidGeodesic.Distance(ellipsoid, 0, 0, 0, value)).Throws<ArgumentOutOfRangeException>();
        }
    }
}
