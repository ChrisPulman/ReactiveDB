// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Binds statically bundled managed spatial scalars.</summary>
internal static class SqlSpatial
{
    /// <summary>Point constructor name.</summary>
    private const string Point = "ST_POINT";

    /// <summary>Statically bundled function names.</summary>
    private static readonly FrozenSet<string> Names = new[] { Point, "ST_X", "ST_Y", "ST_ASTEXT", "ST_GEOMFROMTEXT", "ST_GEOMETRYTYPE", "ST_ISEMPTY" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Resolves spatial functions; this boundary permits connection visibility checks.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Normalized name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>The reader or null for another function.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (!Names.Contains(name))
        {
            return null;
        }

        const int pointArity = 2;
        var arity = name == Point ? pointArity : 1;
        if (args.Count != arity)
        {
            throw new FormatException($"{name} requires {arity} arguments.");
        }

        return row =>
        {
            var value = args[0](row);
            if (name == Point)
            {
                var y = args[1](row);
                return value is null || y is null ? null : new ManagedGeometry(GeometryKind.Point, GeometryDimension.XY, [new GeometryCoordinate(Number(value), Number(y), 0, 0)], []);
            }

            return value is null ? null : Unary(name, value);
        };
    }

    /// <summary>Evaluates a non-null unary operand.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="value">Operand.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">Invalid operand.</exception>
    private static object? Unary(string name, object value)
    {
        if (name == "ST_GEOMFROMTEXT")
        {
            return WktGeometry.Parse(value as string ?? throw new FormatException("Expected WKT text."), CancellationToken.None);
        }

        var geometry = value as ManagedGeometry ?? throw new FormatException("Expected a geometry.");
        if (name == "ST_ASTEXT")
        {
            return WktGeometry.Format(geometry, CancellationToken.None);
        }

        if (name == "ST_GEOMETRYTYPE")
        {
            return geometry.Kind.ToString().ToUpperInvariant();
        }

        if (name == "ST_ISEMPTY")
        {
            return geometry.IsEmpty;
        }

        if (geometry.Kind != GeometryKind.Point)
        {
            throw new FormatException("Coordinate access requires a point.");
        }

        if (geometry.IsEmpty)
        {
            return null;
        }

        return name == "ST_X" ? geometry.Coordinates[0].X : geometry.Coordinates[0].Y;
    }

    /// <summary>Validates a finite numeric ordinate.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>The ordinate.</returns>
    /// <exception cref="FormatException">Invalid ordinate.</exception>
    private static double Number(object value)
    {
        if (Type.GetTypeCode(value.GetType()) is < TypeCode.SByte or > TypeCode.Decimal)
        {
            throw new FormatException("Expected a numeric ordinate.");
        }

        var number = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
        return double.IsFinite(number) ? number : throw new FormatException("Expected a finite ordinate.");
    }
}
