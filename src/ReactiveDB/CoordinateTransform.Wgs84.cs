// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>WGS 84 projection catalog and conversions.</summary>
internal static partial class CoordinateTransform
{
    /// <summary>Ellipsoidal Mercator EPSG identifier.</summary>
    private const int WorldMercator = 3395;

    /// <summary>Offset for northern UTM EPSG identifiers.</summary>
    private const int NorthZoneBase = 32_600;

    /// <summary>Offset for southern UTM EPSG identifiers.</summary>
    private const int SouthZoneBase = 32_700;

    /// <summary>Largest UTM zone number.</summary>
    private const int LastZone = 60;

    /// <summary>Modulus that extracts the UTM zone number.</summary>
    private const int ZoneCodeModulus = 100;

    /// <summary>Ratio of diameter to radius and harmonic multiplier.</summary>
    private const int DiameterFactor = 2;

    /// <summary>Fixed-point iteration count for WGS 84 latitude.</summary>
    private const int InverseIterations = 8;

    /// <summary>Radians corresponding to one degree.</summary>
    private const double RadiansPerDegree = Math.PI / HalfTurn;

    /// <summary>WGS 84 ellipsoid flattening.</summary>
    private const double Flattening = 1 / 298.257_223_563;

    /// <summary>WGS 84 ellipsoid eccentricity.</summary>
    private static readonly double Eccentricity = Math.Sqrt(Flattening * (DiameterFactor - Flattening));

    /// <summary>Checks the version 1 WGS 84 CRS catalog.</summary>
    /// <param name="code">EPSG identifier.</param>
    /// <returns>Whether the system has a managed conversion.</returns>
    internal static bool IsSupported(int code) => code is Geographic or Mercator or WorldMercator || IsUtm(code);

    /// <summary>Checks whether the conversion needs the expanded projection catalog.</summary>
    /// <param name="code">EPSG identifier.</param>
    /// <returns>Whether the extended catalog is needed.</returns>
    private static bool UsesExtendedProjection(int code) => code is not (Geographic or Mercator);

    /// <summary>Determines whether an EPSG identifier denotes a supported UTM zone.</summary>
    /// <param name="code">EPSG identifier.</param>
    /// <returns>Whether the identifier describes a UTM zone.</returns>
    private static bool IsUtm(int code) =>
        code is > NorthZoneBase and <= NorthZoneBase + LastZone or > SouthZoneBase and <= SouthZoneBase + LastZone;

    /// <summary>Converts through the WGS 84 geographic system.</summary>
    /// <param name="east">Easting or longitude.</param>
    /// <param name="north">Northing or latitude.</param>
    /// <param name="source">Source EPSG identifier.</param>
    /// <param name="target">Target EPSG identifier.</param>
    /// <returns>Converted easting and northing.</returns>
    private static (double East, double North) TransformWgs84(double east, double north, int source, int target)
    {
        var geographic = ToGeographic(east, north, source);
        return source == target ? (east, north) : FromGeographic(geographic.East, geographic.North, target);
    }

    /// <summary>Converts to longitude and latitude.</summary>
    /// <param name="east">Easting or longitude.</param>
    /// <param name="north">Northing or latitude.</param>
    /// <param name="source">Source EPSG identifier.</param>
    /// <returns>Longitude and latitude in degrees.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Coordinate is outside the supported domain.</exception>
    private static (double East, double North) ToGeographic(double east, double north, int source)
    {
        if (IsUtm(source))
        {
            return UtmProjection.Inverse(east, north, source % ZoneCodeModulus, source > SouthZoneBase);
        }

        ValidateDomain(east, north, source);
        if (source == Geographic)
        {
            return (east, north);
        }

        var isometric = north / Radius;
        var latitude = source == WorldMercator ? FromIsometric(isometric) : Math.Atan(Math.Sinh(isometric));
        if (Math.Abs(latitude) >= Math.PI / DiameterFactor)
        {
            throw new ArgumentOutOfRangeException(nameof(north), "Northing cannot be represented as a latitude strictly between the poles.");
        }

        return (east / Radius / RadiansPerDegree, latitude / RadiansPerDegree);
    }

    /// <summary>Converts from longitude and latitude.</summary>
    /// <param name="longitude">Longitude in degrees.</param>
    /// <param name="latitude">Latitude.</param>
    /// <param name="target">Target EPSG identifier.</param>
    /// <returns>Converted easting and northing.</returns>
    private static (double East, double North) FromGeographic(double longitude, double latitude, int target) => target switch
    {
        Geographic => (longitude, latitude),
        Mercator => (Radius * longitude * RadiansPerDegree, Radius * Math.Asinh(Math.Tan(latitude * RadiansPerDegree))),
        WorldMercator => (Radius * longitude * RadiansPerDegree, Radius * Isometric(latitude * RadiansPerDegree)),
        _ => UtmProjection.Forward(longitude, latitude, target % ZoneCodeModulus, target > SouthZoneBase),
    };

    /// <summary>Computes ellipsoidal isometric latitude.</summary>
    /// <param name="latitude">Latitude.</param>
    /// <returns>Isometric latitude.</returns>
    private static double Isometric(double latitude) =>
        Math.Asinh(Math.Tan(latitude)) - (Eccentricity * Math.Atanh(Eccentricity * Math.Sin(latitude)));

    /// <summary>Recovers geodetic latitude from isometric latitude.</summary>
    /// <param name="isometric">Ellipsoidal isometric latitude.</param>
    /// <returns>Geodetic latitude in radians.</returns>
    private static double FromIsometric(double isometric)
    {
        var latitude = Math.Atan(Math.Sinh(isometric));

        // The WGS 84 fixed-point correction is contractive.
        for (var i = 0; i < InverseIterations; i++)
        {
            latitude = Math.Atan(Math.Sinh(isometric + (Eccentricity * Math.Atanh(Eccentricity * Math.Sin(latitude)))));
        }

        return latitude;
    }

    /// <summary>EPSG method 9807, fourth-order Krüger series on WGS 84.</summary>
    private static class UtmProjection
    {
        /// <summary>UTM false easting in metres.</summary>
        private const double FalseEasting = 500_000;

        /// <summary>UTM southern hemisphere false northing in metres.</summary>
        private const double SouthFalseNorthing = 10_000_000;

        /// <summary>WGS 84 meridian radius from the fourth-order series times UTM scale.</summary>
        private const double ScaledRadius = 6_364_902.166_165_087;

        /// <summary>Upper guard for the inverse easting domain.</summary>
        private const double MaximumEasting = 1_000_000;

        /// <summary>Southern limit of the UTM latitude domain.</summary>
        private const double SouthLatitude = -80;

        /// <summary>Northern limit of the UTM latitude domain.</summary>
        private const double NorthLatitude = 84;

        /// <summary>Maximum angular distance from the central meridian.</summary>
        private const double HalfZoneDegrees = 3;

        /// <summary>Difference between consecutive UTM central meridians.</summary>
        private const int ZoneWidthDegrees = 6;

        /// <summary>Offset for converting a zone number to its central meridian.</summary>
        private const int MeridianOffset = 183;

        /// <summary>Forward Krüger coefficient for harmonic 1.</summary>
        private const double ForwardHarmonic1 = 8.377_318_206_303_529e-4;

        /// <summary>Forward Krüger coefficient for harmonic 2.</summary>
        private const double ForwardHarmonic2 = 7.608_527_714_248_998e-7;

        /// <summary>Forward Krüger coefficient for harmonic 3.</summary>
        private const double ForwardHarmonic3 = 1.197_638_001_560_523_2e-9;

        /// <summary>Forward Krüger coefficient for harmonic 4.</summary>
        private const double ForwardHarmonic4 = 2.443_376_194_522_063_7e-12;

        /// <summary>Inverse Krüger coefficient for harmonic 1.</summary>
        private const double InverseHarmonic1 = -8.377_321_640_600_574e-4;

        /// <summary>Inverse Krüger coefficient for harmonic 2.</summary>
        private const double InverseHarmonic2 = -5.905_869_567_933_988e-8;

        /// <summary>Inverse Krüger coefficient for harmonic 3.</summary>
        private const double InverseHarmonic3 = -1.673_488_880_354_848_6e-10;

        /// <summary>Inverse Krüger coefficient for harmonic 4.</summary>
        private const double InverseHarmonic4 = -2.167_737_763_022_036_2e-13;

        /// <summary>Gets the forward EPSG 9807 fourth-order Krüger harmonics evaluated for WGS 84.</summary>
        private static ReadOnlySpan<double> ForwardCoefficients =>
        [
            ForwardHarmonic1, ForwardHarmonic2, ForwardHarmonic3, ForwardHarmonic4,
        ];

        /// <summary>Gets the negated inverse Krüger harmonics evaluated for WGS 84.</summary>
        private static ReadOnlySpan<double> InverseCoefficients =>
        [
            InverseHarmonic1, InverseHarmonic2, InverseHarmonic3, InverseHarmonic4,
        ];

        /// <summary>Projects longitude and latitude in an explicit UTM zone.</summary>
        /// <param name="longitude">Longitude in degrees.</param>
        /// <param name="latitude">Latitude.</param>
        /// <param name="zone">UTM zone number.</param>
        /// <param name="south">Whether the zone is in the southern hemisphere.</param>
        /// <returns>Projected metres.</returns>
        internal static (double East, double North) Forward(double longitude, double latitude, int zone, bool south)
        {
            var delta = longitude - Meridian(zone);
            ValidateZone(delta, latitude, south);
            var lambda = delta * RadiansPerDegree;
            var conformal = Math.Atan(Math.Sinh(Isometric(latitude * RadiansPerDegree)));
            var eta = Math.Atanh(Math.Cos(conformal) * Math.Sin(lambda));
            var xi = Math.Atan2(Math.Tan(conformal), Math.Cos(lambda));
            (xi, eta) = ApplySeries(xi, eta, ForwardCoefficients);
            return (FalseEasting + (ScaledRadius * eta), FalseNorthing(south) + (ScaledRadius * xi));
        }

        /// <summary>Recovers longitude and latitude from explicit UTM coordinates.</summary>
        /// <param name="east">Easting or longitude.</param>
        /// <param name="north">Northing or latitude.</param>
        /// <param name="zone">UTM zone number.</param>
        /// <param name="south">Whether the zone is in the southern hemisphere.</param>
        /// <returns>Longitude and latitude in degrees.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Coordinate is outside the supported domain.</exception>
        internal static (double East, double North) Inverse(double east, double north, int zone, bool south)
        {
            if (east is < 0 or > MaximumEasting || north is < 0 or > SouthFalseNorthing)
            {
                throw new ArgumentOutOfRangeException(nameof(east), "UTM easting or northing exceeds the supported domain.");
            }

            var eta = (east - FalseEasting) / ScaledRadius;
            var xi = (north - FalseNorthing(south)) / ScaledRadius;
            (xi, eta) = ApplySeries(xi, eta, InverseCoefficients);
            var conformal = Math.Asin(Math.Sin(xi) / Math.Cosh(eta));
            var latitude = FromIsometric(Math.Asinh(Math.Tan(conformal))) / RadiansPerDegree;
            var delta = Math.Atan2(Math.Sinh(eta), Math.Cos(xi)) / RadiansPerDegree;
            ValidateZone(delta, latitude, south);
            return (Meridian(zone) + delta, latitude);
        }

        /// <summary>Applies the sine and hyperbolic cosine correction series.</summary>
        /// <param name="xi">Normalized northing.</param>
        /// <param name="eta">Normalized easting.</param>
        /// <param name="coefficients">Harmonic coefficients.</param>
        /// <returns>Corrected coordinates.</returns>
        private static (double Xi, double Eta) ApplySeries(double xi, double eta, ReadOnlySpan<double> coefficients)
        {
            var correctedXi = xi;
            var correctedEta = eta;
            for (var index = 0; index < coefficients.Length; index++)
            {
                var harmonic = DiameterFactor * (index + 1);
                correctedXi += coefficients[index] * Math.Sin(harmonic * xi) * Math.Cosh(harmonic * eta);
                correctedEta += coefficients[index] * Math.Cos(harmonic * xi) * Math.Sinh(harmonic * eta);
            }

            return (correctedXi, correctedEta);
        }

        /// <summary>Checks longitude and latitude against the selected UTM zone.</summary>
        /// <param name="delta">Longitude relative to the central meridian.</param>
        /// <param name="latitude">Latitude.</param>
        /// <param name="south">Whether the zone is in the southern hemisphere.</param>
        /// <exception cref="ArgumentOutOfRangeException">Coordinate is outside the supported domain.</exception>
        private static void ValidateZone(double delta, double latitude, bool south)
        {
            // Allow round-trip floating-point error at the domain edges.
            const double tolerance = 1e-8;
            var lowest = south ? SouthLatitude : 0;
            var highest = south ? 0 : NorthLatitude;
            if (Math.Abs(delta) > HalfZoneDegrees + tolerance || latitude < lowest - tolerance || latitude > highest + tolerance)
            {
                throw new ArgumentOutOfRangeException(nameof(latitude), "Coordinates are outside the selected WGS 84 UTM zone or hemisphere.");
            }
        }

        /// <summary>Returns the central meridian in degrees.</summary>
        /// <param name="zone">UTM zone number.</param>
        /// <returns>Central meridian longitude.</returns>
        private static int Meridian(int zone) => (ZoneWidthDegrees * zone) - MeridianOffset;

        /// <summary>Returns the northing offset for the selected hemisphere.</summary>
        /// <param name="south">Whether the zone is in the southern hemisphere.</param>
        /// <returns>False northing in metres.</returns>
        private static double FalseNorthing(bool south) => south ? SouthFalseNorthing : 0;
    }
}
