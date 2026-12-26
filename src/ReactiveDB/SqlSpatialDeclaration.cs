// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Identifies result types for loaded spatial functions.</summary>
internal static class SqlSpatialDeclaration
{
    /// <summary>GEOMETRY result type.</summary>
    private const string GeometryType = "GEOMETRY";

    /// <summary>VARCHAR result type.</summary>
    private const string VarcharType = "VARCHAR";

    /// <summary>BLOB result type.</summary>
    private const string BlobType = "BLOB";

    /// <summary>BOOLEAN result type.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>DOUBLE result type.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>UINTEGER result type.</summary>
    private const string UintegerType = "UINTEGER";

    /// <summary>Canonical function names and their SQL results.</summary>
    private static readonly FrozenDictionary<string, string> Types = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ST_POINT"] = GeometryType,
        ["ST_GEOMFROMTEXT"] = GeometryType,
        ["ST_GEOMFROMWKB"] = GeometryType,
        ["ST_GEOMFROMGEOJSON"] = GeometryType,
        ["ST_ENVELOPE"] = GeometryType,
        ["ST_CENTROID"] = GeometryType,
        ["ST_FLIPCOORDINATES"] = GeometryType,
        ["ST_REVERSE"] = GeometryType,
        ["ST_LINEINTERPOLATEPOINT"] = GeometryType,
        ["ST_LINESUBSTRING"] = GeometryType,
        ["ST_LINELOCATEPOINT"] = DoubleType,
        ["ST_POINTN"] = GeometryType,
        ["ST_STARTPOINT"] = GeometryType,
        ["ST_ENDPOINT"] = GeometryType,
        ["ST_TRANSFORM"] = GeometryType,
        ["ST_ASTEXT"] = VarcharType,
        ["ST_GEOMETRYTYPE"] = VarcharType,
        ["ST_ASGEOJSON"] = VarcharType,
        ["ST_ASWKB"] = BlobType,
        ["ST_ASBINARY"] = BlobType,
        ["ST_ISEMPTY"] = BooleanType,
        ["ST_CONTAINS"] = BooleanType,
        ["ST_INTERSECTS"] = BooleanType,
        ["ST_WITHIN"] = BooleanType,
        ["ST_DWITHIN_SPHEROID"] = BooleanType,
        ["ST_X"] = DoubleType,
        ["ST_Y"] = DoubleType,
        ["ST_AREA"] = DoubleType,
        ["ST_PERIMETER"] = DoubleType,
        ["ST_LENGTH"] = DoubleType,
        ["ST_XMIN"] = DoubleType,
        ["ST_XMAX"] = DoubleType,
        ["ST_YMIN"] = DoubleType,
        ["ST_YMAX"] = DoubleType,
        ["ST_DISTANCE_SPHEROID"] = DoubleType,
        ["ST_NPOINTS"] = UintegerType,
        ["ST_NUMPOINTS"] = UintegerType,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gets the names and return types recognized by the spatial binder.</summary>
    internal static IReadOnlyDictionary<string, string> Functions => Types;

    /// <summary>Resolves the return type without evaluating any arguments.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Declaration, or null for unknown functions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? For(string name) => Types.GetValueOrDefault(name);
}
