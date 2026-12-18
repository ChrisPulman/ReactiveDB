// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Planar point predicates using exact binary coordinate arithmetic.</summary>
internal static class GeometryPointPredicates
{
    /// <summary>Tests whether a surface contains a point in its interior.</summary>
    /// <param name="surface">The surface value.</param>
    /// <param name="point">The point value.</param>
    /// <returns>The computed predicate result.</returns>
    internal static bool Contains(ManagedGeometry surface, ManagedGeometry point) => Locate(surface, point) == 1;

    /// <summary>Tests whether a surface shares an interior or boundary point.</summary>
    /// <param name="surface">The surface value.</param>
    /// <param name="point">The point value.</param>
    /// <returns>The computed predicate result.</returns>
    internal static bool Intersects(ManagedGeometry surface, ManagedGeometry point) => Locate(surface, point) != 0;

    /// <summary>Locates a point relative to a surface.</summary>
    /// <param name="surface">The surface value.</param>
    /// <param name="point">The point value.</param>
    /// <returns>The computed predicate result.</returns>
    private static int Locate(ManagedGeometry surface, ManagedGeometry point)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(point);
        if (point.Kind != GeometryKind.Point || point.Coordinates.Length != 1)
        {
            return 0;
        }

        var coordinate = point.Coordinates[0];
        return double.IsFinite(coordinate.X) && double.IsFinite(coordinate.Y) ? LocateSurface(surface, coordinate) : 0;
    }

    /// <summary>Locates a finite position in a polygon or multipolygon.</summary>
    /// <param name="surface">The surface value.</param>
    /// <param name="point">The point value.</param>
    /// <returns>The computed predicate result.</returns>
    private static int LocateSurface(ManagedGeometry surface, in GeometryCoordinate point)
    {
        if (surface.Kind == GeometryKind.MultiPolygon)
        {
            return LocateComponents(surface, point);
        }

        if (surface.Kind != GeometryKind.Polygon || surface.Children.IsEmpty)
        {
            return 0;
        }

        var shell = LocateRing(surface.Children[0], point);
        if (shell != 1)
        {
            return shell;
        }

        for (var index = 1; index < surface.Children.Length; index++)
        {
            var hole = LocateRing(surface.Children[index], point);
            if (hole != 0)
            {
                return hole == -1 ? -1 : 0;
            }
        }

        return 1;
    }

    /// <summary>Locates a position among components.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="point">The position.</param>
    /// <returns>The location.</returns>
    private static int LocateComponents(ManagedGeometry surface, in GeometryCoordinate point)
    {
        var result = 0;
        foreach (var polygon in surface.Children)
        {
            var location = LocateSurface(polygon, point);
            if (location == 1)
            {
                return 1;
            }

            result = Math.Min(result, location);
        }

        return result;
    }

    /// <summary>Locates a position using a half open ray and envelope pruning.</summary>
    /// <param name="ring">The ring value.</param>
    /// <param name="point">The point value.</param>
    /// <returns>The computed predicate result.</returns>
    private static int LocateRing(ManagedGeometry ring, in GeometryCoordinate point)
    {
        var positions = ring.Coordinates;
        const int minimumRingLength = 4;
        if (ring.Kind != GeometryKind.LineString || positions.Length < minimumRingLength || positions[0] != positions[^1])
        {
            return 0;
        }

        if (!InsideEnvelope(positions, point))
        {
            return 0;
        }

        if (TryIntegralArea(positions, out var integralArea))
        {
            return integralArea == 0 ? 0 : LocateEdges(positions, point);
        }

        var area = BigInteger.Zero;
        for (var index = 1; index < positions.Length; index++)
        {
            area += (Integer(positions[index - 1].X) * Integer(positions[index].Y)) - (Integer(positions[index].X) * Integer(positions[index - 1].Y));
        }

        return area.IsZero ? 0 : LocateEdges(positions, point);
    }

    /// <summary>Prunes points outside finite ring envelopes.</summary>
    /// <param name="positions">The ring positions.</param>
    /// <param name="point">The tested point.</param>
    /// <returns>Whether the point lies within the envelope.</returns>
    private static bool InsideEnvelope(System.Collections.Immutable.ImmutableArray<GeometryCoordinate> positions, in GeometryCoordinate point)
    {
        var minX = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var minY = double.PositiveInfinity;
        var maxY = double.NegativeInfinity;
        foreach (var position in positions)
        {
            if (!double.IsFinite(position.X) || !double.IsFinite(position.Y))
            {
                return false;
            }

            minX = Math.Min(minX, position.X);
            maxX = Math.Max(maxX, position.X);
            minY = Math.Min(minY, position.Y);
            maxY = Math.Max(maxY, position.Y);
        }

        return point.X >= minX && point.X <= maxX && point.Y >= minY && point.Y <= maxY;
    }

    /// <summary>Classifies a point against ring edges.</summary>
    /// <param name="positions">The ring positions.</param>
    /// <param name="point">The point position.</param>
    /// <returns>The point location.</returns>
    private static int LocateEdges(System.Collections.Immutable.ImmutableArray<GeometryCoordinate> positions, in GeometryCoordinate point)
    {
        var inside = false;
        for (var index = 1; index < positions.Length; index++)
        {
            var first = positions[index - 1];
            var second = positions[index];
            var orientation = Orientation(first, second, point);
            if (orientation == 0
                && point.X >= Math.Min(first.X, second.X) && point.X <= Math.Max(first.X, second.X)
                && point.Y >= Math.Min(first.Y, second.Y) && point.Y <= Math.Max(first.Y, second.Y))
            {
                return -1;
            }

            if ((first.Y > point.Y) != (second.Y > point.Y) && (orientation > 0) == (second.Y > first.Y))
            {
                inside = !inside;
            }
        }

        return inside ? 1 : 0;
    }

    /// <summary>Computes an exact determinant sign without tolerance or overflow.</summary>
    /// <param name="first">The first value.</param>
    /// <param name="second">The second value.</param>
    /// <param name="point">The point value.</param>
    /// <returns>The computed predicate result.</returns>
    private static int Orientation(in GeometryCoordinate first, in GeometryCoordinate second, in GeometryCoordinate point)
    {
        if (IsIntegral(first) && IsIntegral(second) && IsIntegral(point))
        {
            var determinant = (((Int128)second.X - (Int128)first.X) * ((Int128)point.Y - (Int128)first.Y))
                - (((Int128)second.Y - (Int128)first.Y) * ((Int128)point.X - (Int128)first.X));
            return determinant.CompareTo(Int128.Zero);
        }

        var ax = Integer(first.X);
        var ay = Integer(first.Y);
        return (((Integer(second.X) - ax) * (Integer(point.Y) - ay)) - ((Integer(second.Y) - ay) * (Integer(point.X) - ax))).Sign;
    }

    /// <summary>Accumulates bounded integral ring area without allocation.</summary>
    /// <param name="positions">The finite ring positions.</param>
    /// <param name="area">The doubled signed ring area.</param>
    /// <returns>Whether bounded integral arithmetic applies.</returns>
    private static bool TryIntegralArea(System.Collections.Immutable.ImmutableArray<GeometryCoordinate> positions, out Int128 area)
    {
        area = 0;
        foreach (var position in positions)
        {
            if (!IsIntegral(position))
            {
                return false;
            }
        }

        // Each product difference is at most 2^81; Int32 ring lengths keep the sum below 2^112.
        for (var index = 1; index < positions.Length; index++)
        {
            var first = positions[index - 1];
            var second = positions[index];
            area += ((Int128)first.X * (Int128)second.Y) - ((Int128)second.X * (Int128)first.Y);
        }

        return true;
    }

    /// <summary>Checks the exact integer arithmetic coordinate domain.</summary>
    /// <param name="position">The position to check.</param>
    /// <returns>Whether both ordinates are bounded integers.</returns>
    private static bool IsIntegral(in GeometryCoordinate position) => IsIntegralOrdinate(position.X) && IsIntegralOrdinate(position.Y);

    /// <summary>Checks a finite exact integer within the conservative determinant bound.</summary>
    /// <param name="value">The ordinate to check.</param>
    /// <returns>Whether the ordinate is safe for integral arithmetic.</returns>
    private static bool IsIntegralOrdinate(double value)
    {
        const double integralBound = 1_099_511_627_776;
        return Math.Abs(value) <= integralBound && value.CompareTo(Math.Truncate(value)) == 0;
    }

    /// <summary>Expresses a finite binary64 value in common subnormal units.</summary>
    /// <param name="value">The finite ordinate.</param>
    /// <returns>The computed predicate result.</returns>
    private static BigInteger Integer(double value)
    {
        const int fractionBits = 52;
        const long fractionMask = 0x000fffffffffffff;
        const int exponentMask = 0x7ff;
        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> fractionBits) & exponentMask);
        var fraction = bits & fractionMask;
        var magnitude = exponent == 0 ? new BigInteger(fraction) : new BigInteger(fraction | (1L << fractionBits)) << (exponent - 1);
        return bits < 0 ? -magnitude : magnitude;
    }
}
