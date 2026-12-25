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
        ["ISFINITE"] = "BOOLEAN",
        ["ISINF"] = "BOOLEAN",
        ["ISNAN"] = "BOOLEAN",
        ["SIGNBIT"] = "BOOLEAN",
        ["UPPER"] = "VARCHAR",
        ["LOWER"] = "VARCHAR",
        ["UCASE"] = "VARCHAR",
        ["SQLITE_TRIM"] = "VARCHAR",
        ["SQLITE_LTRIM"] = "VARCHAR",
        ["SQLITE_RTRIM"] = "VARCHAR",
        ["SQLITE_LOWER"] = "VARCHAR",
        ["SQLITE_UPPER"] = "VARCHAR",
        ["LCASE"] = "VARCHAR",
        ["SINH"] = "DOUBLE",
        ["COSH"] = "DOUBLE",
        ["TANH"] = "DOUBLE",
        ["ASINH"] = "DOUBLE",
        ["ACOSH"] = "DOUBLE",
        ["ATANH"] = "DOUBLE",
        ["SIN"] = "DOUBLE",
        ["COS"] = "DOUBLE",
        ["TAN"] = "DOUBLE",
        ["COT"] = "DOUBLE",
        ["ATAN"] = "DOUBLE",
        ["ASIN"] = "DOUBLE",
        ["ACOS"] = "DOUBLE",
        ["DEGREES"] = "DOUBLE",
        ["RADIANS"] = "DOUBLE",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Identifies fixed text and length results without sampling the input.</summary>
    /// <param name="name">Normalized unary function name.</param>
    /// <returns>Result declaration or null for value inference.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? UnaryType(string name) => Unary.GetValueOrDefault(name);

    /// <summary>Derives unary metadata only where the runtime result retains the input domain.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="name">Normalized unary function name.</param>
    /// <param name="read">Bound operand.</param>
    /// <returns>Result declaration, or null when runtime inference is required.</returns>
    internal static string? UnaryType<T>(string name, Func<T, object?> read)
    {
        var fixedType = UnaryType(name);
        return fixedType is not null || name is not ("ABS" or "CEIL" or "CEILING" or "FLOOR" or "EVEN")
            ? fixedType
            : PreservedType(name, SqlCast.ScalarDeclaration(read));
    }

    /// <summary>Removes only the outer dimension, retaining nested element metadata.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="read">Bound input expression.</param>
    /// <returns>Element declaration when the expression has a known collection type.</returns>
    internal static string? Element<T>(Func<T, object?> read)
    {
        var type = SqlTypeInspection.Declaration(read);
        return type is not null && type.EndsWith(']') ? type[..type.LastIndexOf('[')] : null;
    }

    /// <summary>Derives the element declaration for a text or list operand.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="read">Bound source.</param>
    /// <returns>Text or collection element declaration, or null when unknown.</returns>
    internal static string? ExtractDeclaration<T>(Func<T, object?> read) =>
        string.Equals(SqlTypeInspection.Declaration(read), "VARCHAR", StringComparison.OrdinalIgnoreCase)
            ? "VARCHAR"
            : SqlCollectionDeclaration.Element(read);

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

    /// <summary>Returns the declaration when the operation preserves the numeric carrier.</summary>
    /// <param name="name">Normalized operation.</param>
    /// <param name="type">Declared input.</param>
    /// <returns>Preserved declaration if known.</returns>
    private static string? PreservedType(string name, string? type) =>
        type is "UHUGEINT" or "BIGNUM" or "BIGINT" or "HUGEINT" || (name == "ABS" ? type == "INTEGER" : type == "UBIGINT")
            || ((name is "ABS" or "EVEN") && SqlFinite.IsFloating(type))
            ? type
            : null;
}
