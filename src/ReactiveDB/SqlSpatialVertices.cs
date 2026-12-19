// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds geometry vertex access and counting functions.</summary>
internal static class SqlSpatialVertices
{
    /// <summary>The indexed vertex function.</summary>
    private const string PointName = "ST_POINTN";

    /// <summary>Binds a vertex operation to row argument evaluators.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="name">The function name, ignoring case.</param>
    /// <param name="args">The argument evaluators.</param>
    /// <returns>The evaluator, or null for an unknown name.</returns>
    /// <exception cref="ArgumentNullException">The name or arguments are null.</exception>
    /// <exception cref="FormatException">The argument list is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        var normalized = name.ToUpperInvariant();
        if (normalized is not (PointName or "ST_STARTPOINT" or "ST_ENDPOINT" or "ST_NPOINTS" or "ST_NUMPOINTS"))
        {
            return null;
        }

        const int indexedArity = 2;
        var arity = normalized == PointName ? indexedArity : 1;
        if (args.Count != arity || args.Exists(static argument => argument is null))
        {
            throw new FormatException($"{name} requires {arity} non-null argument evaluators.");
        }

        var input = args[0];
        if (normalized == PointName)
        {
            var index = args[1];
            return row => Indexed(input(row), index(row));
        }

        return row => Unary(normalized, input(row));
    }

    /// <summary>Evaluates a unary vertex function with SQL null propagation.</summary>
    /// <param name="name">The normalized function name.</param>
    /// <param name="value">The geometry value.</param>
    /// <returns>The vertex, count, or SQL null.</returns>
    /// <exception cref="FormatException">The value is not a geometry.</exception>
    private static object? Unary(string name, object? value)
    {
        if (value is null)
        {
            return null;
        }

        var geometry = RequireGeometry(value);
        if (name is "ST_NPOINTS" or "ST_NUMPOINTS")
        {
            return Count(geometry);
        }

        return Vertex(geometry, name == "ST_STARTPOINT" ? 1 : -1);
    }

    /// <summary>Evaluates a one-based or negative vertex index.</summary>
    /// <param name="value">The geometry value.</param>
    /// <param name="index">The signed integer index.</param>
    /// <returns>The vertex or SQL null.</returns>
    /// <exception cref="FormatException">An operand has an invalid type.</exception>
    private static ManagedGeometry? Indexed(object? value, object? index)
    {
        if (value is null || index is null)
        {
            return null;
        }

        var geometry = RequireGeometry(value);
        var position = index switch
        {
            int number => number,
            long number => number,
            _ => throw new FormatException("ST_PointN requires an INTEGER index."),
        };
        return Vertex(geometry, position);
    }

    /// <summary>Validates a geometry operand.</summary>
    /// <param name="value">The non-null operand.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="FormatException">The operand is not a geometry.</exception>
    private static ManagedGeometry RequireGeometry(object value) =>
        value as ManagedGeometry ?? throw new FormatException("Expected a geometry argument.");

    /// <summary>Counts every stored vertex, including ring closures and nested components.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <returns>The vertex count.</returns>
    private static uint Count(ManagedGeometry geometry)
    {
        var count = (uint)geometry.Coordinates.Length;
        foreach (var child in geometry.Children)
        {
            count = checked(count + Count(child));
        }

        return count;
    }

    /// <summary>Extracts a line vertex without losing its coordinate layout.</summary>
    /// <param name="geometry">The input geometry.</param>
    /// <param name="index">The one-based forward or negative backward index.</param>
    /// <returns>A point, or null for other kinds, empty lines or invalid positions.</returns>
    private static ManagedGeometry? Vertex(ManagedGeometry geometry, long index)
    {
        if (geometry.Kind != GeometryKind.LineString)
        {
            return null;
        }

        var count = geometry.Coordinates.Length;
        if (index == 0 || index < -count || index > count)
        {
            return null;
        }

        return new(GeometryKind.Point, geometry.Dimension, [geometry.Coordinates[(int)(index < 0 ? count + index : index - 1)]], []);
    }
}
