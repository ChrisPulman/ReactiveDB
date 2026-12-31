// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Binds explicit coordinate reference transformations.</summary>
internal static class SqlSpatialTransform
{
    /// <summary>Required argument count.</summary>
    private const int Required = 3;

    /// <summary>Maximum argument count.</summary>
    private const int Maximum = 4;

    /// <summary>Prefix on accepted CRS identifiers.</summary>
    private const string EpsgPrefix = "EPSG:";

    /// <summary>Minimum complete identifier length.</summary>
    private const int ShortIdentifierLength = 9;

    /// <summary>Maximum complete identifier length.</summary>
    private const int LongIdentifierLength = 10;

    /// <summary>Geographic identifier.</summary>
    private const int Geographic = 4326;

    /// <summary>Binds a geometry transformation with longitude X by default.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Bound evaluator.</returns>
    /// <exception cref="FormatException">Invalid function or arguments.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        if (!name.Equals("ST_TRANSFORM", StringComparison.OrdinalIgnoreCase) || args.Count is < Required or > Maximum)
        {
            throw new FormatException("ST_Transform requires geometry, source, target and optional always_xy.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < args.Count; index++)
            {
                values[index] = args[index](row);
                if (values[index] is null)
                {
                    return null;
                }
            }

            if (values[0] is not ManagedGeometry geometry || (values.Length == Maximum && values[Required] is not bool))
            {
                throw new FormatException("Expected geometry and boolean always_xy.");
            }

            var source = Code(values[1]);
            var target = Code(values[2]);
            var xy = values.Length == Required || (bool)values[Required]!;
            return Transform(geometry, source, target, xy);
        };
    }

    /// <summary>Reads a supported explicit identifier.</summary>
    /// <param name="value">Identifier.</param>
    /// <returns>Numeric identifier.</returns>
    /// <exception cref="FormatException">Unsupported identifier.</exception>
    private static int Code(object? value)
    {
        if (value is string text && text.Length is ShortIdentifierLength or LongIdentifierLength
            && text.StartsWith(EpsgPrefix, StringComparison.Ordinal) && text[EpsgPrefix.Length] != '0'
            && int.TryParse(text.AsSpan(EpsgPrefix.Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var code)
            && CoordinateTransform.IsSupported(code))
        {
            return code;
        }

        throw new FormatException($"Unsupported coordinate reference system '{value}'. Expected EPSG:4326, EPSG:3857, EPSG:3395 or a WGS 84 UTM identifier.");
    }

    /// <summary>Recursively transforms coordinates without changing topology or extra ordinates.</summary>
    /// <param name="geometry">Shape.</param>
    /// <param name="source">Source code.</param>
    /// <param name="target">Target code.</param>
    /// <param name="xy">Whether axes use east first.</param>
    /// <returns>Transformed shape.</returns>
    private static ManagedGeometry Transform(ManagedGeometry geometry, int source, int target, bool xy)
    {
        var coordinates = geometry.Coordinates.Select(coordinate =>
        {
            var pair = CoordinateTransform.Transform(coordinate.X, coordinate.Y, source, target, !xy && source == Geographic, !xy && target == Geographic);
            return coordinate with { X = pair.First, Y = pair.Second };
        }).ToImmutableArray();
        return new(geometry.Kind, geometry.Dimension, coordinates, geometry.Children.Select(child => Transform(child, source, target, xy)).ToImmutableArray());
    }
}
