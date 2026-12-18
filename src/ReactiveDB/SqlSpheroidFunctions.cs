// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds point distances on terrestrial reference ellipsoids.</summary>
internal static class SqlSpheroidFunctions
{
    /// <summary>Number of point operands.</summary>
    private const int PointCount = 2;

    /// <summary>Binds a spheroid distance evaluator.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>The evaluator, or null for an unrelated function.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(args);
        if (name is not ("ST_DISTANCE_SPHEROID" or "ST_DWITHIN_SPHEROID"))
        {
            return null;
        }

        var within = name == "ST_DWITHIN_SPHEROID";
        var required = PointCount + (within ? 1 : 0);
        if (args.Count < required || args.Count > required + 1)
        {
            throw new FormatException("Invalid spheroid function arity.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = args[index](row);
            }

            if (Array.Exists(values, static value => value is null))
            {
                return null;
            }

            if (values[0] is not ManagedGeometry first || values[1] is not ManagedGeometry second || first.Kind != GeometryKind.Point || second.Kind != GeometryKind.Point)
            {
                throw new FormatException("Spheroid measurements require points.");
            }

            var ellipsoid = GeodesicEllipsoid.Wgs84;
            if (values.Length > required)
            {
                ellipsoid = values[required] switch
                {
                    string model when model.Equals("WGS84", StringComparison.OrdinalIgnoreCase) => GeodesicEllipsoid.Wgs84,
                    string model when model.Equals("GRS80", StringComparison.OrdinalIgnoreCase) => GeodesicEllipsoid.Grs80,
                    _ => throw new FormatException("Unknown reference ellipsoid."),
                };
            }

            var threshold = within ? Convert.ToDouble(values[PointCount], System.Globalization.CultureInfo.InvariantCulture) : 0;
            if (!double.IsFinite(threshold) || threshold < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(args), "Distance threshold must be finite and nonnegative.");
            }

            if (first.IsEmpty || second.IsEmpty)
            {
                return within ? false : null;
            }

            var a = first.Coordinates[0];
            var b = second.Coordinates[0];
            var distance = EllipsoidGeodesic.Distance(ellipsoid, a.X, a.Y, b.X, b.Y);
            return within ? distance <= threshold : distance;
        };
    }
}
