// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Binds geometry coordinate transformations.</summary>
internal static class SqlSpatialFlip
{
    /// <summary>Binds a supported transformation.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="name">The function name.</param>
    /// <param name="args">The argument evaluators.</param>
    /// <returns>The evaluator, or null for an unknown name.</returns>
    /// <exception cref="ArgumentNullException">The name or argument list is null.</exception>
    /// <exception cref="FormatException">The argument list is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        var normalized = name.ToUpperInvariant();
        if (normalized is not ("ST_FLIPCOORDINATES" or "ST_REVERSE"))
        {
            return null;
        }

        if (args.Count != 1 || args[0] is null)
        {
            throw new FormatException($"{name} requires exactly one non-null argument evaluator.");
        }

        var argument = args[0];
        return row => Evaluate(argument(row), normalized == "ST_REVERSE");
    }

    /// <summary>Transforms a nullable geometry operand.</summary>
    /// <param name="value">The operand.</param>
    /// <param name="reverse">Whether to reverse vertices instead of swapping axes.</param>
    /// <returns>The transformed geometry or null.</returns>
    /// <exception cref="FormatException">The operand is not a geometry.</exception>
    private static ManagedGeometry? Evaluate(object? value, bool reverse)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not ManagedGeometry geometry)
        {
            throw new FormatException("Expected a geometry operand.");
        }

        return Transform(geometry, reverse);
    }

    /// <summary>Transforms every coordinate while preserving component structure.</summary>
    /// <param name="geometry">The input shape.</param>
    /// <param name="reverse">Whether to reverse vertices.</param>
    /// <returns>A transformed shape.</returns>
    private static ManagedGeometry Transform(ManagedGeometry geometry, bool reverse)
    {
        var coordinates = ImmutableArray.CreateBuilder<GeometryCoordinate>(geometry.Coordinates.Length);
        for (var i = 0; i < geometry.Coordinates.Length; i++)
        {
            var coordinate = geometry.Coordinates[reverse ? geometry.Coordinates.Length - i - 1 : i];
            coordinates.Add(reverse ? coordinate : new(coordinate.Y, coordinate.X, coordinate.Z, coordinate.M));
        }

        var children = ImmutableArray.CreateBuilder<ManagedGeometry>(geometry.Children.Length);
        foreach (var child in geometry.Children)
        {
            children.Add(Transform(child, reverse));
        }

        return new(geometry.Kind, geometry.Dimension, coordinates.MoveToImmutable(), children.MoveToImmutable());
    }
}
