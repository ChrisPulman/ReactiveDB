// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds planar bounds and envelope constructors for managed geometries.</summary>
internal static class SqlSpatialBounds
{
    /// <summary>The maximum combined number of components and positions per evaluation.</summary>
    private const int MaximumItems = 1_000_000;

    /// <summary>Binds a bounds function.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument evaluators.</param>
    /// <returns>The evaluator or null for an unknown function.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="FormatException">The argument count or evaluator is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        var normalized = name.ToUpperInvariant();
        if (normalized is not ("ST_ENVELOPE" or "ST_XMIN" or "ST_XMAX" or "ST_YMIN" or "ST_YMAX"))
        {
            return null;
        }

        const int arity = 1;
        if (args.Count != arity || args[0] is null)
        {
            throw new FormatException($"{name} requires exactly one non-null argument evaluator.");
        }

        var argument = args[0];
        return row => Evaluate(normalized, argument(row));
    }

    /// <summary>Collects planar extrema within a fixed traversal budget.</summary>
    /// <param name="geometry">Root geometry.</param>
    /// <returns>The minimum and maximum ordinates.</returns>
    /// <exception cref="FormatException">A component is invalid or exceeds the budget.</exception>
    internal static (double MinimumX, double MinimumY, double MaximumX, double MaximumY) Collect(ManagedGeometry geometry)
    {
        var minimumX = double.PositiveInfinity;
        var minimumY = double.PositiveInfinity;
        var maximumX = double.NegativeInfinity;
        var maximumY = double.NegativeInfinity;
        var pending = new Stack<ManagedGeometry>();
        pending.Push(geometry);
        var remaining = MaximumItems - 1;
        while (pending.TryPop(out var component))
        {
            if (component is null || !Enum.IsDefined(component.Kind))
            {
                throw new FormatException("Geometry contains an invalid component.");
            }

            var items = (long)component.Coordinates.Length + component.Children.Length;
            if (items > remaining)
            {
                throw new FormatException("Geometry bounds traversal exceeds its item budget.");
            }

            remaining -= (int)items;
            foreach (var coordinate in component.Coordinates)
            {
                if (!double.IsFinite(coordinate.X) || !double.IsFinite(coordinate.Y))
                {
                    throw new FormatException("Geometry bounds require finite planar coordinates.");
                }

                minimumX = Math.Min(minimumX, coordinate.X);
                minimumY = Math.Min(minimumY, coordinate.Y);
                maximumX = Math.Max(maximumX, coordinate.X);
                maximumY = Math.Max(maximumY, coordinate.Y);
            }

            foreach (var child in component.Children)
            {
                pending.Push(child);
            }
        }

        return (minimumX, minimumY, maximumX, maximumY);
    }

    /// <summary>Evaluates one operand with bounded, iterative traversal.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="value">Geometry operand.</param>
    /// <returns>The planar bound, envelope, or SQL null.</returns>
    /// <exception cref="FormatException">The operand is invalid or exceeds the traversal budget.</exception>
    private static object? Evaluate(string name, object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not ManagedGeometry geometry)
        {
            throw new FormatException($"{name} requires a geometry operand.");
        }

        var (minimumX, minimumY, maximumX, maximumY) = Collect(geometry);
        if (name == "ST_ENVELOPE")
        {
            return Envelope(minimumX, minimumY, maximumX, maximumY);
        }

        return double.IsPositiveInfinity(minimumX) ? null : name switch
        {
            "ST_XMIN" => minimumX,
            "ST_XMAX" => maximumX,
            "ST_YMIN" => minimumY,
            _ => maximumY,
        };
    }

    /// <summary>Constructs an XY envelope including empty and coincident bounds.</summary>
    /// <param name="minimumX">Minimum X.</param>
    /// <param name="minimumY">Minimum Y.</param>
    /// <param name="maximumX">Maximum X.</param>
    /// <param name="maximumY">Maximum Y.</param>
    /// <returns>The envelope geometry.</returns>
    private static ManagedGeometry Envelope(double minimumX, double minimumY, double maximumX, double maximumY)
    {
        if (double.IsPositiveInfinity(minimumX))
        {
            return new(GeometryKind.Point, GeometryDimension.XY, [], []);
        }

        var first = new GeometryCoordinate(minimumX, minimumY, 0, 0);
        if (minimumX.CompareTo(maximumX) == 0 && minimumY.CompareTo(maximumY) == 0)
        {
            return new(GeometryKind.Point, GeometryDimension.XY, [first], []);
        }

        var ring = new ManagedGeometry(GeometryKind.LineString, GeometryDimension.XY, [first, new(maximumX, minimumY, 0, 0), new(maximumX, maximumY, 0, 0), new(minimumX, maximumY, 0, 0), first], []);
        return new(GeometryKind.Polygon, GeometryDimension.XY, [], [ring]);
    }
}
