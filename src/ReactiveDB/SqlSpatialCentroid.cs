// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds the planar centroid of managed simple features.</summary>
internal static class SqlSpatialCentroid
{
    /// <summary>Triangle centroid divisor.</summary>
    private const double TriangleVertices = 3;

    /// <summary>Segment midpoint multiplier.</summary>
    private const double Half = 0.5;

    /// <summary>Binds the centroid operation.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument evaluators.</param>
    /// <returns>A bound evaluator or null for an unknown function.</returns>
    /// <exception cref="ArgumentNullException">Name or argument list is null.</exception>
    /// <exception cref="FormatException">Arity or an evaluator is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        if (!name.Equals("ST_CENTROID", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (args.Count != 1 || args.Exists(static argument => argument is null))
        {
            throw new FormatException("ST_Centroid requires exactly one non-null argument evaluator.");
        }

        var argument = args[0];
        return row => Evaluate(argument(row));
    }

    /// <summary>Evaluates a nullable geometry operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>A planar point, an empty point, or SQL null.</returns>
    /// <exception cref="FormatException">The operand is not a geometry.</exception>
    private static ManagedGeometry? Evaluate(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not ManagedGeometry geometry)
        {
            throw new FormatException("ST_Centroid requires a geometry operand.");
        }

        var points = new WeightedCoordinates();
        var lines = new WeightedCoordinates();
        var areas = new WeightedCoordinates();
        Accumulate(geometry, points, lines, areas);
        var selected = points;
        if (lines.Weight != 0)
        {
            selected = lines;
        }

        if (areas.Weight != 0)
        {
            selected = areas;
        }

        return new(GeometryKind.Point, GeometryDimension.XY, selected.Result(), []);
    }

    /// <summary>Visits primitive components and preserves effective dimension precedence.</summary>
    /// <param name="geometry">Component.</param>
    /// <param name="points">Point moments.</param>
    /// <param name="lines">Segment moments.</param>
    /// <param name="areas">Surface moments.</param>
    private static void Accumulate(ManagedGeometry geometry, WeightedCoordinates points, WeightedCoordinates lines, WeightedCoordinates areas)
    {
        Validate(geometry);

        if (geometry.Kind == GeometryKind.Point)
        {
            foreach (var coordinate in geometry.Coordinates)
            {
                points.Add(coordinate.X, coordinate.Y, 1);
            }
        }
        else if (geometry.Kind == GeometryKind.LineString)
        {
            AddPath(geometry, points, lines);
        }

        for (var index = 0; index < geometry.Children.Length; index++)
        {
            var child = geometry.Children[index];
            Accumulate(child, points, lines, areas);
            if (geometry.Kind == GeometryKind.Polygon)
            {
                AddRing(child, index == 0 ? 1 : -1, areas);
            }
        }
    }

    /// <summary>Validates the kind and planar coordinates.</summary>
    /// <param name="geometry">Component.</param>
    /// <exception cref="ArgumentException">Kind or coordinates are invalid.</exception>
    private static void Validate(ManagedGeometry geometry)
    {
        if (!Enum.IsDefined(geometry.Kind))
        {
            throw new ArgumentException("Unknown geometry kind.", nameof(geometry));
        }

        foreach (var coordinate in geometry.Coordinates)
        {
            if (!double.IsFinite(coordinate.X) || !double.IsFinite(coordinate.Y))
            {
                throw new ArgumentException("Planar coordinates must be finite.", nameof(geometry));
            }
        }
    }

    /// <summary>Adds length weighted segment midpoints with a point fallback.</summary>
    /// <param name="path">Path.</param>
    /// <param name="points">Point moments.</param>
    /// <param name="lines">Segment moments.</param>
    private static void AddPath(ManagedGeometry path, WeightedCoordinates points, WeightedCoordinates lines)
    {
        var length = 0.0;
        for (var index = 1; index < path.Coordinates.Length; index++)
        {
            var previous = path.Coordinates[index - 1];
            var current = path.Coordinates[index];
            var weight = double.Hypot(current.X - previous.X, current.Y - previous.Y);
            lines.Add((previous.X * Half) + (current.X * Half), (previous.Y * Half) + (current.Y * Half), weight);
            length += weight;
        }

        if (length != 0 || path.Coordinates.IsEmpty)
        {
            return;
        }

        var first = path.Coordinates[0];
        points.Add(first.X, first.Y, 1);
    }

    /// <summary>Adds orientation independent ring moments, subtracting interior rings.</summary>
    /// <param name="ring">Ring.</param>
    /// <param name="sign">Shell or hole multiplier.</param>
    /// <param name="areas">Surface moments.</param>
    private static void AddRing(ManagedGeometry ring, double sign, WeightedCoordinates areas)
    {
        if (ring.Coordinates.IsEmpty)
        {
            return;
        }

        var origin = ring.Coordinates[0];
        var triangles = new WeightedCoordinates();
        for (var index = 1; index < ring.Coordinates.Length - 1; index++)
        {
            var first = ring.Coordinates[index];
            var second = ring.Coordinates[index + 1];
            var x = first.X - origin.X;
            var y = first.Y - origin.Y;
            var nextX = second.X - origin.X;
            var nextY = second.Y - origin.Y;
            var product = nextX * y;
            var determinant = Math.FusedMultiplyAdd(x, nextY, -product) - Math.FusedMultiplyAdd(nextX, y, -product);
            triangles.Add((x + nextX) / TriangleVertices, (y + nextY) / TriangleVertices, determinant);
        }

        if (triangles.Weight == 0)
        {
            return;
        }

        var centroid = triangles.Result()[0];
        areas.Add(origin.X + centroid.X, origin.Y + centroid.Y, Math.Abs(triangles.Weight) * sign);
    }

    /// <summary>Accumulates compensated moments relative to the first sample.</summary>
    [System.Diagnostics.DebuggerDisplay("Weight = {Weight}")]
    private sealed class WeightedCoordinates
    {
        /// <summary>Number of accumulated moments.</summary>
        private const int MomentCount = 3;

        /// <summary>Vertical moment index.</summary>
        private const int VerticalMoment = 2;

        /// <summary>Weight, horizontal moment, and vertical moment.</summary>
        private readonly double[] _sums = new double[MomentCount];

        /// <summary>Compensation for each running moment.</summary>
        private readonly double[] _corrections = new double[MomentCount];

        /// <summary>First sample horizontal position.</summary>
        private double _originX;

        /// <summary>First sample vertical position.</summary>
        private double _originY;

        /// <summary>Whether a nonzero sample has established the origin.</summary>
        private bool _initialized;

        /// <summary>Gets the total weight.</summary>
        internal double Weight => _sums[0];

        /// <summary>Adds a sample and its weight.</summary>
        /// <param name="x">Horizontal position.</param>
        /// <param name="y">Vertical position.</param>
        /// <param name="weight">Sample weight.</param>
        internal void Add(double x, double y, double weight)
        {
            if (weight == 0)
            {
                return;
            }

            if (!_initialized)
            {
                _originX = x;
                _originY = y;
                _initialized = true;
            }

            AddMoment(0, weight);
            AddMoment(1, (x - _originX) * weight);
            AddMoment(VerticalMoment, (y - _originY) * weight);
        }

        /// <summary>Materializes the mean or an empty position array.</summary>
        /// <returns>The planar position.</returns>
        internal System.Collections.Immutable.ImmutableArray<GeometryCoordinate> Result() => Weight == 0
            ? []
            : [new(Finite(_originX + (_sums[1] / Weight)), Finite(_originY + (_sums[VerticalMoment] / Weight)), 0, 0)];

        /// <summary>Rejects nonfinite intermediate moments.</summary>
        /// <param name="value">Moment.</param>
        /// <returns>The finite moment.</returns>
        /// <exception cref="OverflowException">A moment exceeds the finite range.</exception>
        private static double Finite(double value) => double.IsFinite(value) ? value : throw new OverflowException("Centroid moments exceed the finite numeric range.");

        /// <summary>Adds a compensated finite moment.</summary>
        /// <param name="index">Moment index.</param>
        /// <param name="value">Moment.</param>
        private void AddMoment(int index, double value)
        {
            var adjusted = Finite(value) - _corrections[index];
            var next = Finite(_sums[index] + adjusted);
            _corrections[index] = (next - _sums[index]) - adjusted;
            _sums[index] = next;
        }
    }
}
