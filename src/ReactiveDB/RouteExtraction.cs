// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Extracts positions and sections along managed paths.</summary>
internal static class RouteExtraction
{
    /// <summary>Finds a position at a fraction of the path length.</summary>
    /// <param name="line">Source path.</param>
    /// <param name="fraction">Fraction of the path length.</param>
    /// <returns>A point retaining the source coordinate layout.</returns>
    internal static ManagedGeometry Point(ManagedGeometry line, double fraction)
    {
        if (line.IsEmpty)
        {
            return new(GeometryKind.Point, line.Dimension, [], []);
        }

        var length = RouteMath.Length(line);
        var coordinate = length == 0 ? line.Coordinates[0] : Position(line, fraction, length, out _);
        return new(GeometryKind.Point, line.Dimension, [coordinate], []);
    }

    /// <summary>Extracts the section between two fractions of the path length.</summary>
    /// <param name="line">Source path.</param>
    /// <param name="start">Starting fraction.</param>
    /// <param name="end">Ending fraction.</param>
    /// <returns>The section, or a point when its length is zero.</returns>
    internal static ManagedGeometry Substring(ManagedGeometry line, double start, double end)
    {
        if (start >= end)
        {
            return Point(line, start);
        }

        if (line.IsEmpty)
        {
            return new(GeometryKind.LineString, line.Dimension, [], []);
        }

        var length = RouteMath.Length(line);
        if (length == 0)
        {
            return new(GeometryKind.Point, line.Dimension, [line.Coordinates[0]], []);
        }

        var first = Position(line, start, length, out var from);
        var last = Position(line, end, length, out var to);
        var count = to - from;
        if (count > 0 && line.Coordinates[from].Equals(first))
        {
            from++;
            count--;
        }

        const int endpoints = 2;
        var coordinates = ImmutableArray.CreateBuilder<GeometryCoordinate>(count + endpoints);
        coordinates.Add(first);
        coordinates.AddRange(line.Coordinates.AsSpan(from, count));
        coordinates.Add(last);
        return new(GeometryKind.LineString, line.Dimension, coordinates.MoveToImmutable(), []);
    }

    /// <summary>Interpolates a coordinate along a nonzero length path.</summary>
    /// <param name="line">Source path.</param>
    /// <param name="fraction">Fraction of the path length.</param>
    /// <param name="length">Total path length.</param>
    /// <param name="next">Index of the segment end.</param>
    /// <returns>The interpolated coordinate.</returns>
    private static GeometryCoordinate Position(ManagedGeometry line, double fraction, double length, out int next)
    {
        next = 1;
        if (fraction == 0)
        {
            return line.Coordinates[0];
        }

        if (fraction >= 1)
        {
            next = line.Coordinates.Length - 1;
            return line.Coordinates[^1];
        }

        var target = fraction * length;
        var distance = 0D;

        // The same ordered sum produced length, so a positive segment reaches the target.
        while (true)
        {
            var first = line.Coordinates[next - 1];
            var last = line.Coordinates[next];
            var segment = RouteMath.Distance(first, last);
            if (segment > 0 && target <= distance + segment)
            {
                return RouteMath.Interpolate(first, last, (target - distance) / segment);
            }

            distance += segment;
            next++;
        }
    }
}
