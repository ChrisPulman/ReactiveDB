// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Provides planar route measurements and coordinate interpolation.</summary>
internal static class RouteMath
{
    /// <summary>Measures the total planar length of a line.</summary>
    /// <param name="line">Line whose consecutive positions define the segments.</param>
    /// <returns>The sum of the segment lengths.</returns>
    /// <exception cref="FormatException">A segment or total length is not finite.</exception>
    internal static double Length(ManagedGeometry line)
    {
        var length = 0D;
        for (var index = 1; index < line.Coordinates.Length; index++)
        {
            length += Distance(line.Coordinates[index - 1], line.Coordinates[index]);
        }

        return double.IsFinite(length) ? length : throw new FormatException("Route length must be finite.");
    }

    /// <summary>Measures the planar distance between two positions.</summary>
    /// <param name="a">First position.</param>
    /// <param name="b">Second position.</param>
    /// <returns>The Euclidean distance in XY.</returns>
    /// <exception cref="FormatException">The distance is not finite.</exception>
    internal static double Distance(in GeometryCoordinate a, in GeometryCoordinate b)
    {
        var distance = double.Hypot(b.X - a.X, b.Y - a.Y);
        return double.IsFinite(distance) ? distance : throw new FormatException("Route segment length must be finite.");
    }

    /// <summary>Interpolates every ordinate between two positions.</summary>
    /// <param name="a">First position.</param>
    /// <param name="b">Second position.</param>
    /// <param name="fraction">Fraction along the segment.</param>
    /// <returns>The interpolated position, including elevation and measure.</returns>
    internal static GeometryCoordinate Interpolate(in GeometryCoordinate a, in GeometryCoordinate b, double fraction)
    {
        if (fraction <= 0)
        {
            return a;
        }

        return fraction >= 1
            ? b
            : new(
                ((1 - fraction) * a.X) + (fraction * b.X),
                ((1 - fraction) * a.Y) + (fraction * b.Y),
                ((1 - fraction) * a.Z) + (fraction * b.Z),
                ((1 - fraction) * a.M) + (fraction * b.M));
    }

    /// <summary>Projects a position onto a planar segment.</summary>
    /// <param name="a">Segment start.</param>
    /// <param name="b">Segment end.</param>
    /// <param name="point">Position to project.</param>
    /// <param name="length">Segment length.</param>
    /// <returns>A fraction clamped to the segment, or zero for a zero length segment.</returns>
    internal static double Project(in GeometryCoordinate a, in GeometryCoordinate b, in GeometryCoordinate point, double length)
    {
        if (length == 0)
        {
            return 0;
        }

        var projected = ((point.X - a.X) * ((b.X - a.X) / length)) + ((point.Y - a.Y) * ((b.Y - a.Y) / length));
        return Math.Clamp(projected / length, 0, 1);
    }
}
