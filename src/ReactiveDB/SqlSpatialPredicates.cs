// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds exact planar geometry predicates.</summary>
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

        if (name == "ST_WITHIN")
        {
            (first, second) = (second, first);
        }

        return GeometryPredicates.Evaluate(first, second, name != IntersectsName);
    }
}
