// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Locates a point along a line by planar distance.</summary>
internal static class RouteLocation
{
    /// <summary>Finds the fraction of the line nearest to the point.</summary>
    /// <param name="line">The line to search.</param>
    /// <param name="point">The point to locate.</param>
    /// <returns>The normalized distance along the line, or <see langword="null"/> if either geometry is empty.</returns>
    /// <exception cref="FormatException">The route length is not finite.</exception>
    internal static double? Locate(ManagedGeometry line, ManagedGeometry point)
    {
        if (line.IsEmpty || point.IsEmpty)
        {
            return null;
        }

        var coordinates = line.Coordinates;
        var target = point.Coordinates[0];
        var totalLength = 0D;
        var nearestLength = 0D;
        var nearestDistance = double.PositiveInfinity;
        for (var index = 1; index < coordinates.Length; index++)
        {
            var start = coordinates[index - 1];
            var end = coordinates[index];
            var length = RouteMath.Distance(start, end);
            var fraction = RouteMath.Project(start, end, target, length);
            var projected = RouteMath.Interpolate(start, end, fraction);
            var distance = RouteMath.Distance(projected, target);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestLength = totalLength + (length * fraction);
            }

            totalLength += length;
        }

        if (!double.IsFinite(totalLength))
        {
            throw new FormatException("Route length must be finite.");
        }

        return totalLength == 0 ? 0 : nearestLength / totalLength;
    }
}
