// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds geometry fragment interchange expressions.</summary>
internal static class SqlSpatialGeoJson
{
    /// <summary>Binds a supported single operand geometry conversion.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Operand expressions.</param>
    /// <returns>The conversion, or null for unsupported signatures.</returns>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count != 1 || name is not ("ST_ASGEOJSON" or "ST_GEOMFROMGEOJSON"))
        {
            return null;
        }

        var operand = args[0];
        ArgumentNullException.ThrowIfNull(operand);
        return row => ConvertValue(name, operand(row));
    }

    /// <summary>Converts one evaluated operand.</summary>
    /// <param name="name">Conversion name.</param>
    /// <param name="value">Evaluated value.</param>
    /// <returns>Converted value.</returns>
    /// <exception cref="FormatException">The operand type is invalid.</exception>
    private static object? ConvertValue(string name, object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (name == "ST_ASGEOJSON")
        {
            return value is ManagedGeometry geometry
                ? GeometryGeoJsonCodec.Serialize(geometry, CancellationToken.None)
                : throw new FormatException("ST_AsGeoJSON requires a geometry.");
        }

        return value is string json
            ? GeometryGeoJsonCodec.Parse(json, CancellationToken.None)
            : throw new FormatException("ST_GeomFromGeoJSON requires JSON text.");
    }
}
