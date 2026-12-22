// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Derives collection result types from bound operands without reading a row.</summary>
internal static class SqlCollectionDeclaration
{
    /// <summary>Unary results that retain a fixed declaration inside and outside collection lambdas.</summary>
    private static readonly FrozenDictionary<string, string> Unary = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["LENGTH"] = "BIGINT",
        ["LEN"] = "BIGINT",
        ["CHAR_LENGTH"] = "BIGINT",
        ["CHARACTER_LENGTH"] = "BIGINT",
        ["STRLEN"] = "BIGINT",
        ["BIT_LENGTH"] = "BIGINT",
        ["UPPER"] = "VARCHAR",
        ["LOWER"] = "VARCHAR",
        ["UCASE"] = "VARCHAR",
        ["LCASE"] = "VARCHAR",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Identifies fixed text and length results without sampling the input.</summary>
    /// <param name="name">Normalized unary function name.</param>
    /// <returns>Result declaration or null for value inference.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? UnaryType(string name) => Unary.GetValueOrDefault(name);

    /// <summary>Removes only the outer dimension, retaining nested element metadata.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="read">Bound input expression.</param>
    /// <returns>Element declaration when the expression has a known collection type.</returns>
    internal static string? Element<T>(Func<T, object?> read)
    {
        var type = SqlTypeInspection.Declaration(read);
        return type is not null && type.EndsWith(']') ? type[..type.LastIndexOf('[')] : null;
    }

    /// <summary>Retains a list declaration or widens a fixed array to a variable-length list.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="read">Bound input expression.</param>
    /// <returns>Variable-length result declaration or null for dynamic inference.</returns>
    internal static string? List<T>(Func<T, object?> read)
    {
        var type = SqlTypeInspection.Declaration(read);
        if (type is null || !type.EndsWith(']'))
        {
            return null;
        }

        const int suffixLength = 2;
        return type[^suffixLength] == '[' ? type : string.Concat(type.AsSpan(0, type.LastIndexOf('[')), "[]");
    }
}
