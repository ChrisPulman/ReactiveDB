// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds planar surface and point predicates.</summary>
internal static class SqlSpatialPredicates
{
    /// <summary>The normalized intersection function name.</summary>
    private const string IntersectsName = "ST_INTERSECTS";

    /// <summary>Binds a supported spatial predicate.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="name">The function name.</param>
    /// <param name="args">The argument evaluators.</param>
    /// <returns>The evaluator, or null for an unknown name.</returns>
    /// <exception cref="ArgumentNullException">The name or argument list is null.</exception>
    /// <exception cref="FormatException">The argument list does not contain two evaluators.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        var normalized = name.ToUpperInvariant();
        if (normalized is not ("ST_CONTAINS" or IntersectsName or "ST_WITHIN"))
        {
            return null;
        }

        const int arity = 2;
        if (args.Count != arity || args.Exists(static argument => argument is null))
        {
            throw new FormatException($"{name} requires exactly two non-null argument evaluators.");
        }

        var left = args[0];
        var right = args[1];
        return row => Evaluate(normalized, left(row), right(row));
    }

    /// <summary>Evaluates a supported pair of spatial operands.</summary>
    /// <param name="name">The normalized name.</param>
    /// <param name="left">The first operand.</param>
    /// <param name="right">The second operand.</param>
    /// <returns>The predicate result or SQL null.</returns>
    /// <exception cref="FormatException">An operand is not a managed geometry.</exception>
    private static bool? Evaluate(string name, object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (left is not ManagedGeometry first || right is not ManagedGeometry second)
        {
            throw new FormatException($"{name} requires geometry operands.");
        }

        var intersects = name == IntersectsName;
        if (IsPointIntersection(intersects, first, second))
        {
            return IntersectsPoints(first, second);
        }

        if (name == "ST_WITHIN" || (intersects && first.Kind == GeometryKind.Point))
        {
            (first, second) = (second, first);
        }

        Validate(name, first, second);
        return intersects
            ? GeometryPointPredicates.Intersects(first, second)
            : GeometryPointPredicates.Contains(first, second);
    }

    /// <summary>Identifies a point intersection operation.</summary>
    /// <param name="intersects">Whether intersection is requested.</param>
    /// <param name="first">The first geometry.</param>
    /// <param name="second">The second geometry.</param>
    /// <returns>Whether both operands are points for intersection.</returns>
    private static bool IsPointIntersection(bool intersects, ManagedGeometry first, ManagedGeometry second) =>
        intersects && first.Kind == GeometryKind.Point && second.Kind == GeometryKind.Point;

    /// <summary>Compares nonempty points in the XY plane.</summary>
    /// <param name="first">The first point.</param>
    /// <param name="second">The second point.</param>
    /// <returns>Whether the points share an XY position.</returns>
    private static bool IntersectsPoints(ManagedGeometry first, ManagedGeometry second) =>
        !first.IsEmpty && !second.IsEmpty
        && first.Coordinates[0].X.CompareTo(second.Coordinates[0].X) == 0
        && first.Coordinates[0].Y.CompareTo(second.Coordinates[0].Y) == 0;

    /// <summary>Validates the supported surface and point combination.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="first">The surface.</param>
    /// <param name="second">The point.</param>
    /// <exception cref="FormatException">The geometry kinds are unsupported.</exception>
    private static void Validate(string name, ManagedGeometry first, ManagedGeometry second)
    {
        if (first.Kind is not (GeometryKind.Polygon or GeometryKind.MultiPolygon) || second.Kind != GeometryKind.Point)
        {
            throw new FormatException($"{name} supports a polygon or multipolygon surface and a point; received {first.Kind} and {second.Kind}.");
        }
    }
}
