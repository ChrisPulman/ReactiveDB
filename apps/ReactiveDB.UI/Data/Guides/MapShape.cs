// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Shape of one row.</summary>
/// <param name="Row">Index of the row in the result.</param>
/// <param name="Points">Points of all parts.</param>
/// <param name="Parts">Parts in drawing order.</param>
/// <param name="Bounds">Rectangle around the shape.</param>
internal sealed record MapShape(int Row, MapPoint[] Points, MapPart[] Parts, MapBounds Bounds)
{
    /// <summary>Gets the most important kind of the parts.</summary>
    internal ShapeKind Kind => Parts[^1].Kind;

    /// <summary>Measures how far a point is from the shape.</summary>
    /// <param name="x">Horizontal value.</param>
    /// <param name="y">Vertical value.</param>
    /// <param name="stretch">Factor that makes horizontal units as long as vertical ones.</param>
    /// <returns>The distance in vertical units, which is zero within an area.</returns>
    internal double Distance(double x, double y, double stretch)
    {
        var nearest = double.PositiveInfinity;
        var isInside = false;
        foreach (var part in Parts)
        {
            var last = part.Start + part.Count - 1;
            if (part.Kind is ShapeKind.Point)
            {
                for (var index = part.Start; index <= last; index++)
                {
                    nearest = Math.Min(nearest, ToLine(index, index, x, y, stretch));
                }

                continue;
            }

            for (var index = part.Start; index < last; index++)
            {
                nearest = Math.Min(nearest, ToLine(index, index + 1, x, y, stretch));
                isInside ^= part.Kind is ShapeKind.Area && Crosses(index, x, y);
            }
        }

        return isInside ? 0 : nearest;
    }

    /// <summary>Reports whether a ray to the right of a point crosses a line, which tells inside from outside when all crossings are counted.</summary>
    /// <param name="index">First point of the line.</param>
    /// <param name="x">Horizontal value.</param>
    /// <param name="y">Vertical value.</param>
    /// <returns>Whether it crosses the line.</returns>
    private bool Crosses(int index, double x, double y)
    {
        var (start, end) = (Points[index], Points[index + 1]);
        return (start.Y > y) != (end.Y > y) && x < ((end.X - start.X) * (y - start.Y) / (end.Y - start.Y)) + start.X;
    }

    /// <summary>Measures the distance to a line between two points.</summary>
    /// <param name="first">Index of the first point.</param>
    /// <param name="last">Index of the last point.</param>
    /// <param name="x">Horizontal value.</param>
    /// <param name="y">Vertical value.</param>
    /// <param name="stretch">Factor for horizontal units.</param>
    /// <returns>The distance.</returns>
    private double ToLine(int first, int last, double x, double y, double stretch)
    {
        var (startX, startY) = ((Points[first].X - x) * stretch, Points[first].Y - y);
        var (lengthX, lengthY) = (((Points[last].X - x) * stretch) - startX, Points[last].Y - y - startY);
        var square = (lengthX * lengthX) + (lengthY * lengthY);
        var share = square == 0 ? 0 : Math.Clamp(-((startX * lengthX) + (startY * lengthY)) / square, 0, 1);
        return double.Hypot(startX + (share * lengthX), startY + (share * lengthY));
    }
}
