// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds planar geometry measurement functions.</summary>
internal static class SqlSpatialMeasurements
{
    /// <summary>Binds a measurement to its argument evaluator.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>The evaluator, or null for an unknown function.</returns>
    /// <exception cref="FormatException">The argument count is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("ST_AREA" or "ST_PERIMETER" or "ST_LENGTH"))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        var input = args[0];
        return row => Measure(name, input(row));
    }

    /// <summary>Measures a geometry or propagates SQL null.</summary>
    /// <param name="name">Measurement function.</param>
    /// <param name="value">Geometry value.</param>
    /// <returns>The measurement or null.</returns>
    /// <exception cref="FormatException">The input is not a geometry.</exception>
    private static double? Measure(string name, object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is not ManagedGeometry geometry)
        {
            throw new FormatException($"{name} requires a geometry argument.");
        }

        return name switch
        {
            "ST_AREA" => GeometryMeasurements.Area(geometry, CancellationToken.None),
            "ST_PERIMETER" => GeometryMeasurements.Perimeter(geometry, CancellationToken.None),
            _ => GeometryMeasurements.Length(geometry, CancellationToken.None),
        };
    }
}
