// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Transforms finite coordinate pairs with explicitly selected axis order.</summary>
internal static partial class CoordinateTransform
{
    /// <summary>Geographic EPSG code.</summary>
    private const int Geographic = 4326;

    /// <summary>Projected EPSG code.</summary>
    private const int Mercator = 3857;

    /// <summary>Pole latitude.</summary>
    private const double Pole = 90;

    /// <summary>The spherical radius in metres.</summary>
    private const double Radius = 6_378_137;

    /// <summary>Degrees in a half turn.</summary>
    private const double HalfTurn = 180;

    /// <summary>Transforms supported WGS 84 coordinates without clamping.</summary>
    /// <param name="first">First ordinate.</param>
    /// <param name="second">Second ordinate.</param>
    /// <param name="source">Source EPSG code.</param>
    /// <param name="target">Target EPSG code.</param>
    /// <param name="sourceNorthFirst">Whether the source north/latitude axis comes first.</param>
    /// <param name="targetNorthFirst">Whether the target north/latitude axis comes first.</param>
    /// <returns>The ordered transformed pair.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An identifier or coordinate is outside the supported domain.</exception>
    internal static (double First, double Second) Transform(double first, double second, int source, int target, bool sourceNorthFirst, bool targetNorthFirst)
    {
        ValidateCode(source);
        ValidateCode(target);
        if (!double.IsFinite(first) || !double.IsFinite(second))
        {
            throw new ArgumentOutOfRangeException(nameof(first), "Coordinates must be finite.");
        }

        var (east, north) = sourceNorthFirst ? (second, first) : (first, second);
        var pair = UsesExtendedProjection(source) || UsesExtendedProjection(target)
            ? TransformWgs84(east, north, source, target)
            : TransformLegacy(east, north, source, target);
        return targetNorthFirst ? (pair.North, pair.East) : pair;
    }

    /// <summary>Applies the original geographic and Web Mercator conversion.</summary>
    /// <param name="east">Easting or longitude.</param>
    /// <param name="north">Northing or latitude.</param>
    /// <param name="source">Source EPSG identifier.</param>
    /// <param name="target">Target EPSG identifier.</param>
    /// <returns>Converted easting and northing.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Converted latitude is outside the domain.</exception>
    private static (double East, double North) TransformLegacy(double east, double north, int source, int target)
    {
        ValidateDomain(east, north, source);

        if (source != target)
        {
            if (source == Geographic)
            {
                east *= Radius * Math.PI / HalfTurn;
                north = Radius * Math.Asinh(Math.Tan(north * Math.PI / HalfTurn));
            }
            else
            {
                east *= HalfTurn / (Radius * Math.PI);
                north = Math.Atan(Math.Sinh(north / Radius)) * HalfTurn / Math.PI;
                if (Math.Abs(north) >= Pole)
                {
                    throw new ArgumentOutOfRangeException(nameof(north), "Northing cannot be represented as a latitude strictly between the poles.");
                }
            }
        }

        return (east, north);
    }

    /// <summary>Validates the source coordinate domain.</summary>
    /// <param name="east">East ordinate.</param>
    /// <param name="north">North ordinate.</param>
    /// <param name="source">Source code.</param>
    /// <exception cref="ArgumentOutOfRangeException">Coordinate is outside the domain.</exception>
    private static void ValidateDomain(double east, double north, int source)
    {
        if (source == Geographic)
        {
            if (Math.Abs(east) > HalfTurn || Math.Abs(north) >= Pole)
            {
                throw new ArgumentOutOfRangeException(nameof(east), "Longitude must be within 180 degrees and latitude strictly between the poles.");
            }
        }
        else if (Math.Abs(east) > Radius * Math.PI)
        {
            throw new ArgumentOutOfRangeException(nameof(east), "Easting exceeds the longitude domain.");
        }
    }

    /// <summary>Rejects unsupported coordinate reference systems.</summary>
    /// <param name="code">EPSG identifier.</param>
    /// <exception cref="ArgumentOutOfRangeException">The identifier is unsupported.</exception>
    private static void ValidateCode(int code)
    {
        if (!IsSupported(code))
        {
            throw new ArgumentOutOfRangeException(nameof(code), $"Unsupported coordinate reference system EPSG:{code}.");
        }
    }
}
