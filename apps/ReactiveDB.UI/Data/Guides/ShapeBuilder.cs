// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Collects the coordinates of one shape. It can be used again for the next one.</summary>
internal sealed class ShapeBuilder
{
    /// <summary>Points of all parts.</summary>
    private readonly List<MapPoint> _points = [];

    /// <summary>Finished parts.</summary>
    private readonly List<MapPart> _parts = [];

    /// <summary>First point of the current part.</summary>
    private int _start;

    /// <summary>Rectangle around the coordinates.</summary>
    private MapBounds _bounds = MapBounds.Empty;

    /// <summary>Adds a point. Values that are not finite are left out.</summary>
    /// <param name="x">Horizontal value.</param>
    /// <param name="y">Vertical value.</param>
    internal void Add(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y))
        {
            return;
        }

        _points.Add(new(x, y));
        _bounds = _bounds.With(x, y);
    }

    /// <summary>Finishes the coordinates that were added since the last part.</summary>
    /// <param name="kind">How they are drawn.</param>
    /// <param name="isHole">Whether the ring cuts a hole into the area.</param>
    internal void Close(ShapeKind kind, bool isHole = false)
    {
        var count = _points.Count - _start;
        if (count == 0)
        {
            return;
        }

        // Outer rings and holes run in different directions, so that areas that lie on top of each other stay filled.
        if (kind is ShapeKind.Area && IsClockwise(_start, count) != isHole)
        {
            _points.Reverse(_start, count);
        }

        _parts.Add(new(kind, _start, count));
        _start += count;
    }

    /// <summary>Returns the shape and starts the next one.</summary>
    /// <param name="row">Row of the shape.</param>
    /// <returns>The shape, or null when it has no coordinates.</returns>
    internal MapShape? Build(int row)
    {
        var shape = _parts.Count == 0 ? null : new MapShape(row, [.. _points], [.. _parts], _bounds);
        Clear();
        return shape;
    }

    /// <summary>Drops everything that was added.</summary>
    internal void Clear()
    {
        _points.Clear();
        _parts.Clear();
        _start = 0;
        _bounds = MapBounds.Empty;
    }

    /// <summary>Reports in which direction a ring runs.</summary>
    /// <param name="start">First point.</param>
    /// <param name="count">Number of points.</param>
    /// <returns>Whether it runs clockwise on a map with north at the top.</returns>
    private bool IsClockwise(int start, int count)
    {
        var area = 0D;
        for (var index = 0; index < count; index++)
        {
            var (current, next) = (_points[start + index], _points[start + ((index + 1) % count)]);
            area += (next.X - current.X) * (next.Y + current.Y);
        }

        return area > 0;
    }
}
