// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Solves the shortest inverse geodesic using exact ellipsoidal integrals.</summary>
internal static class EllipsoidGeodesic
{
    /// <summary>Angular classification tolerance in degrees, below two nanometres on terrestrial models.</summary>
    private const double CoordinateTolerance = 1e-14;

    /// <summary>Converts degrees to radians.</summary>
    private const double RadiansPerDegree = Math.PI / 180;

    /// <summary>Latitude of a pole in degrees.</summary>
    private const double PoleLatitude = 90;

    /// <summary>Longitude of the opposite meridian in degrees.</summary>
    private const double HalfTurn = 180;

    /// <summary>Longitude of a complete rotation in degrees.</summary>
    private const double FullTurn = 360;

    /// <summary>Iterations sufficient to resolve a binary64 azimuth bracket.</summary>
    private const int InverseIterations = 64;

    /// <summary>Positive Gauss-Legendre abscissa 1.</summary>
    private const double Node1 = 0.09501250983763744;

    /// <summary>Gauss-Legendre weight 1.</summary>
    private const double Weight1 = 0.1894506104550685;

    /// <summary>Positive Gauss-Legendre abscissa 2.</summary>
    private const double Node2 = 0.2816035507792589;

    /// <summary>Gauss-Legendre weight 2.</summary>
    private const double Weight2 = 0.1826034150449236;

    /// <summary>Positive Gauss-Legendre abscissa 3.</summary>
    private const double Node3 = 0.4580167776572274;

    /// <summary>Gauss-Legendre weight 3.</summary>
    private const double Weight3 = 0.16915651939500254;

    /// <summary>Positive Gauss-Legendre abscissa 4.</summary>
    private const double Node4 = 0.6178762444026438;

    /// <summary>Gauss-Legendre weight 4.</summary>
    private const double Weight4 = 0.14959598881657673;

    /// <summary>Positive Gauss-Legendre abscissa 5.</summary>
    private const double Node5 = 0.755404408355003;

    /// <summary>Gauss-Legendre weight 5.</summary>
    private const double Weight5 = 0.12462897125553387;

    /// <summary>Positive Gauss-Legendre abscissa 6.</summary>
    private const double Node6 = 0.8656312023878318;

    /// <summary>Gauss-Legendre weight 6.</summary>
    private const double Weight6 = 0.09515851168249278;

    /// <summary>Positive Gauss-Legendre abscissa 7.</summary>
    private const double Node7 = 0.9445750230732326;

    /// <summary>Gauss-Legendre weight 7.</summary>
    private const double Weight7 = 0.06225352393864789;

    /// <summary>Positive Gauss-Legendre abscissa 8.</summary>
    private const double Node8 = 0.9894009349916499;

    /// <summary>Gauss-Legendre weight 8.</summary>
    private const double Weight8 = 0.027152459411754095;

    /// <summary>Factor used for bisection and eccentricity.</summary>
    private const double DoubleFactor = 2;

    /// <summary>Gets positive abscissae for sixteen-point Gauss-Legendre integration.</summary>
    private static ReadOnlySpan<double> Nodes => [Node1, Node2, Node3, Node4, Node5, Node6, Node7, Node8];

    /// <summary>Gets weights corresponding to <see cref="Nodes"/>.</summary>
    private static ReadOnlySpan<double> Weights => [Weight1, Weight2, Weight3, Weight4, Weight5, Weight6, Weight7, Weight8];

    /// <summary>Returns shortest surface distance in metres with longitude before latitude, in degrees.</summary>
    /// <param name="ellipsoid">Declared reference ellipsoid.</param>
    /// <param name="longitude1">Finite first longitude; whole rotations are normalized.</param>
    /// <param name="latitude1">First latitude in [-90,90].</param>
    /// <param name="longitude2">Finite second longitude; whole rotations are normalized.</param>
    /// <param name="latitude2">Second latitude in [-90,90].</param>
    /// <returns>The shortest ellipsoidal distance in metres.</returns>
    /// <exception cref="ArgumentNullException">The ellipsoid is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is non-finite or latitude is outside its domain.</exception>
    internal static double Distance(GeodesicEllipsoid ellipsoid, double longitude1, double latitude1, double longitude2, double latitude2)
    {
        ArgumentNullException.ThrowIfNull(ellipsoid);
        ValidateCoordinate(longitude1, latitude1);
        ValidateCoordinate(longitude2, latitude2);
        var longitude = Math.Abs(Math.IEEERemainder((longitude2 % FullTurn) - (longitude1 % FullTurn), FullTurn));
        if (Math.Abs(latitude1 - latitude2) < CoordinateTolerance && (longitude == 0 || Math.Abs(Math.Abs(latitude1) - PoleLatitude) < CoordinateTolerance))
        {
            return 0;
        }

        (latitude1, latitude2) = CanonicalLatitudes(latitude1, latitude2);

        var ratio = 1 - ellipsoid.Flattening;
        var beta1 = -Math.Abs(Math.Atan2(ratio * Math.Sin(latitude1 * RadiansPerDegree), Math.Cos(latitude1 * RadiansPerDegree)));
        var beta2 = Math.Atan2(ratio * Math.Sin(latitude2 * RadiansPerDegree), Math.Cos(latitude2 * RadiansPerDegree));
        var eccentricitySquared = ellipsoid.Flattening * (DoubleFactor - ellipsoid.Flattening);
        var secondEccentricitySquared = eccentricitySquared / (ratio * ratio);
        var polarRadius = ellipsoid.SemiMajorAxis * ratio;
        if (Math.Abs(Math.Abs(latitude1) - PoleLatitude) < CoordinateTolerance || longitude == 0)
        {
            return polarRadius * Integrate(beta1, beta2, secondEccentricitySquared, ratio).Distance;
        }

        if (Math.Abs(longitude - HalfTurn) < CoordinateTolerance)
        {
            return polarRadius * Integrate(-Math.PI - beta1, beta2, secondEccentricitySquared, ratio).Distance;
        }

        var target = longitude * RadiansPerDegree;
        return latitude1 == 0 && target <= Math.PI * ratio
            ? ellipsoid.SemiMajorAxis * target
            : SolveInverse(beta1, beta2, target, eccentricitySquared, ratio, polarRadius);
    }

    /// <summary>Orders and reflects endpoints into the canonical southern starting hemisphere.</summary>
    /// <param name="latitude1">First latitude.</param>
    /// <param name="latitude2">Second latitude.</param>
    /// <returns>Canonical latitude pair.</returns>
    private static (double First, double Second) CanonicalLatitudes(double latitude1, double latitude2)
    {
        // Canonical endpoints: -pi/2 <= beta1 <= beta2 <= -beta1. This makes
        // arrival north-going and brackets every shortest oblate solution in [0,pi].
        if (Math.Abs(latitude1) < Math.Abs(latitude2))
        {
            (latitude1, latitude2) = (latitude2, latitude1);
        }

        if (latitude1 > 0)
        {
            latitude1 = -latitude1;
            latitude2 = -latitude2;
        }

        return (latitude1, latitude2);
    }

    /// <summary>Bisects the initial azimuth against the exact longitude integral.</summary>
    /// <param name="beta1">First reduced latitude.</param>
    /// <param name="beta2">Second reduced latitude.</param>
    /// <param name="target">Longitude separation in radians.</param>
    /// <param name="eccentricitySquared">Ellipsoid eccentricity squared.</param>
    /// <param name="ratio">Polar to equatorial axis ratio.</param>
    /// <param name="polarRadius">Polar radius in metres.</param>
    /// <returns>Shortest distance in metres.</returns>
    private static double SolveInverse(double beta1, double beta2, double target, double eccentricitySquared, double ratio, double polarRadius)
    {
        var secondEccentricitySquared = eccentricitySquared / (ratio * ratio);
        var lower = 0.0;
        var upper = Math.PI;
        var sinBeta1 = Math.Sin(beta1);
        var cosBeta1 = Math.Cos(beta1);
        var sinBeta2 = Math.Sin(beta2);
        var distance = 0.0;
        for (var iteration = 0; iteration < InverseIterations; iteration++)
        {
            var azimuth = (lower + upper) / DoubleFactor;
            var sinAlpha0 = Math.Sin(azimuth) * cosBeta1;
            var cosSigma1 = Math.Cos(azimuth) * cosBeta1;

            // Difference of squares preserves precision at almost symmetric latitudes.
            var cosSigma2 = Math.Sqrt((cosSigma1 * cosSigma1) + ((sinBeta1 - sinBeta2) * (sinBeta1 + sinBeta2)));
            var sigma1 = Math.Atan2(sinBeta1, cosSigma1);
            var sigma2 = Math.Atan2(sinBeta2, cosSigma2);
            var omega = Math.Atan2(
                sinAlpha0 * ((cosSigma1 * sinBeta2) - (sinBeta1 * cosSigma2)),
                (cosSigma1 * cosSigma2) + (sinAlpha0 * sinAlpha0 * sinBeta1 * sinBeta2));
            var integral = Integrate(sigma1, sigma2, secondEccentricitySquared * (1 - (sinAlpha0 * sinAlpha0)), ratio);
            var computedLongitude = omega - (eccentricitySquared * sinAlpha0 * integral.Correction);
            distance = polarRadius * integral.Distance;
            if (computedLongitude < target)
            {
                lower = azimuth;
            }
            else
            {
                upper = azimuth;
            }
        }

        return distance;
    }

    /// <summary>Rejects non-finite longitude and invalid geodetic latitude.</summary>
    /// <param name="longitude">Longitude in degrees.</param>
    /// <param name="latitude">Latitude in degrees.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is non-finite or latitude is outside its domain.</exception>
    private static void ValidateCoordinate(double longitude, double latitude)
    {
        if (!double.IsFinite(longitude))
        {
            throw new ArgumentOutOfRangeException(nameof(longitude));
        }

        if (!double.IsFinite(latitude) || latitude < -PoleLatitude || latitude > PoleLatitude)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude));
        }
    }

    /// <summary>Integrates distance and rationalized longitude correction on the auxiliary sphere.</summary>
    /// <param name="start">Starting spherical arc.</param>
    /// <param name="end">Ending spherical arc.</param>
    /// <param name="ellipticParameterSquared">Second eccentricity squared times cos(alpha0) squared.</param>
    /// <param name="axisRatio">Polar to equatorial axis ratio.</param>
    /// <returns>Dimensionless distance and longitude correction integrals.</returns>
    private static (double Distance, double Correction) Integrate(double start, double end, double ellipticParameterSquared, double axisRatio)
    {
        var midpoint = (start + end) / DoubleFactor;
        var halfLength = (end - start) / DoubleFactor;
        var distance = 0.0;
        var correction = 0.0;
        for (var index = 0; index < Nodes.Length; index++)
        {
            var offset = halfLength * Nodes[index];
            var leftSin = Math.Sin(midpoint - offset);
            var rightSin = Math.Sin(midpoint + offset);
            var left = Math.Sqrt(1 + (ellipticParameterSquared * leftSin * leftSin));
            var right = Math.Sqrt(1 + (ellipticParameterSquared * rightSin * rightSin));
            distance += Weights[index] * (left + right);
            correction += Weights[index] * ((1 / (1 + (axisRatio * left))) + (1 / (1 + (axisRatio * right))));
        }

        return (halfLength * distance, halfLength * correction);
    }
}
