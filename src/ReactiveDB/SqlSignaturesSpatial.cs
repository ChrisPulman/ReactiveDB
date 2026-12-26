// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers signatures of the explicitly loaded spatial extension.</summary>
internal static class SqlSignaturesSpatial
{
    /// <summary>Catalog declaration for <c>line:GEOMETRY</c>.</summary>
    private const string Line = "line:GEOMETRY";

    /// <summary>Catalog declaration for <c>BOOLEAN</c>.</summary>
    private const string Boolean = "BOOLEAN";

    /// <summary>Catalog declaration for <c>DOUBLE</c>.</summary>
    private const string Double = "DOUBLE";

    /// <summary>Adds geometry construction, inspection and calculation signatures.</summary>
    /// <param name="registry">Signature destination.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        const string geometry = "GEOMETRY";
        const string value = "geometry:GEOMETRY";
        const string first = "first:GEOMETRY";
        const string second = "second:GEOMETRY";
        const string ellipsoid = "ellipsoid:VARCHAR";
        registry.Scalar("st_point", geometry, "x:DOUBLE", "y:DOUBLE");
        registry.Scalar("st_geomfromtext st_geomfromgeojson", geometry, "text:VARCHAR");
        registry.Scalar("st_geomfromwkb", geometry, "binary:BLOB");
        registry.Scalar("st_astext st_geometrytype st_asgeojson", "VARCHAR", value);
        registry.Scalar("st_aswkb st_asbinary", "BLOB", value);
        registry.Scalar("st_isempty", Boolean, value);
        registry.Scalar("st_envelope st_centroid st_flipcoordinates st_reverse st_startpoint st_endpoint", geometry, value);
        registry.Scalar("st_x st_y st_area st_perimeter st_length st_xmin st_xmax st_ymin st_ymax", Double, value);
        registry.Scalar("st_contains st_intersects st_within", Boolean, first, second);
        registry.Scalar("st_npoints st_numpoints", "UINTEGER", value);
        registry.Scalar("st_pointn", geometry, value, "position:BIGINT");
        registry.Scalar("st_lineinterpolatepoint", geometry, Line, "fraction:DOUBLE");
        registry.Scalar("st_linesubstring", geometry, Line, "start_fraction:DOUBLE", "end_fraction:DOUBLE");
        registry.Scalar("st_linelocatepoint", Double, Line, "point:GEOMETRY");
        registry.Scalar("st_transform", geometry, value, "source_crs:VARCHAR", "target_crs:VARCHAR");
        registry.Scalar("st_transform", geometry, value, "source_crs:VARCHAR", "target_crs:VARCHAR", "always_xy:BOOLEAN");
        registry.Scalar("st_distance_spheroid", Double, first, second);
        registry.Scalar("st_distance_spheroid", Double, first, second, ellipsoid);
        registry.Scalar("st_dwithin_spheroid", Boolean, first, second, "distance:DOUBLE");
        registry.Scalar("st_dwithin_spheroid", Boolean, first, second, "distance:DOUBLE", ellipsoid);
    }
}
