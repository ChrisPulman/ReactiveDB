// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds binary geometry interchange functions.</summary>
internal static class SqlSpatialBinary
{
    /// <summary>Binds a binary geometry conversion.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>The bound function, or null for an unrelated name.</returns>
    /// <exception cref="FormatException">The argument count is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("ST_ASWKB" or "ST_ASBINARY" or "ST_GEOMFROMWKB"))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Binary geometry conversion requires one argument.");
        }

        return name == "ST_GEOMFROMWKB"
            ? row => args[0](row) is { } value ? WkbGeometry.Parse(SqlBlob.Bytes(value).ToArray(), CancellationToken.None) : null
            : row => args[0](row) is { } value ? Write(value) : null;
    }

    /// <summary>Encodes a geometry as little-endian WKB.</summary>
    /// <param name="value">Geometry operand.</param>
    /// <returns>Binary representation.</returns>
    /// <exception cref="FormatException">The operand is not a valid geometry.</exception>
    private static Blob Write(object value) => value is ManagedGeometry geometry
        ? new Blob(WkbGeometry.Write(geometry, true, CancellationToken.None))
        : throw new FormatException("Expected a geometry value.");
}
