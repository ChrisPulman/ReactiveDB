// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declares a spherical or terrestrial oblate reference ellipsoid in metres.</summary>
internal sealed class GeodesicEllipsoid
{
    /// <summary>Largest supported flattening; quadrature is designed for terrestrial ellipsoids.</summary>
    internal const double MaximumFlattening = 0.02;

    /// <summary>Shared equatorial radius of the WGS 84 and GRS 80 models in metres.</summary>
    private const double ReferenceRadius = 6_378_137;

    /// <summary>WGS 84 inverse flattening.</summary>
    private const double WgsInverseFlattening = 298.257223563;

    /// <summary>GRS 80 inverse flattening.</summary>
    private const double GrsInverseFlattening = 298.257222101;

    /// <summary>Initializes a new instance of the <see cref="GeodesicEllipsoid"/> class.</summary>
    /// <param name="semiMajorAxis">Finite positive equatorial radius in metres.</param>
    /// <param name="flattening">Flattening (a-b)/a between zero and <see cref="MaximumFlattening"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The radius or flattening is outside the supported domain.</exception>
    internal GeodesicEllipsoid(double semiMajorAxis, double flattening)
    {
        if (!double.IsFinite(semiMajorAxis) || semiMajorAxis <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(semiMajorAxis));
        }

        if (!double.IsFinite(flattening) || flattening < 0 || flattening > MaximumFlattening)
        {
            throw new ArgumentOutOfRangeException(nameof(flattening));
        }

        SemiMajorAxis = semiMajorAxis;
        Flattening = flattening;
    }

    /// <summary>Gets the WGS 84 reference ellipsoid.</summary>
    internal static GeodesicEllipsoid Wgs84 { get; } = new(ReferenceRadius, 1 / WgsInverseFlattening);

    /// <summary>Gets the GRS 80 reference ellipsoid.</summary>
    internal static GeodesicEllipsoid Grs80 { get; } = new(ReferenceRadius, 1 / GrsInverseFlattening);

    /// <summary>Gets the equatorial radius in metres.</summary>
    internal double SemiMajorAxis { get; }

    /// <summary>Gets the dimensionless flattening.</summary>
    internal double Flattening { get; }
}
