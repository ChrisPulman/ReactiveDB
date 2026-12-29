// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Derives collection result types from bound operands without reading a row.</summary>
internal static class SqlCollectionDeclaration
{
    /// <summary>Signed integer declaration.</summary>
    private const string IntegerType = "INTEGER";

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
        return fixedType is not null || (name != "ABS" && !IsDirectional(name))
            ? fixedType
            : PreservedType(name, SqlCast.ScalarDeclaration(read));
    }

    /// <summary>Preserves existing coercion rules while exposing additional result types to projections.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="read">Operand reader.</param>
    /// <param name="operation">Scalar kernel.</param>
    /// <returns>Null-propagating scalar reader.</returns>
    internal static Func<T, object?> BindUnary<T>(string name, Func<T, object?> read, Func<object, object> operation)
    {
        Func<T, object?> evaluate = row => read(row) is { } value ? operation(value) : null;
        var type = UnaryType(name, read);
        return type is null ? SqlProjectionReader<T>.Bind(evaluate, ProjectedType(name, read)) : SqlDeclaredReader<T>.Bind(evaluate, type);
    }

    /// <summary>Resolves unary functions for an operand that is typed only as a projection.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Result declaration or null.</returns>
    internal static string? UnaryResult(string name, string? type)
    {
        var input = SqlOperatorType.Name(type);
        return (name == "ABS" || IsDirectional(name) ? PreservedType(name, input) : null) ?? MeasuredType(name, input);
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

    /// <summary>Resolves width-sensitive and fixed scalar projections.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="read">Bound operand.</param>
    /// <returns>The projected type where statically known.</returns>
    private static string? ProjectedType<T>(string name, Func<T, object?> read) =>
        name switch
        {
            "SIGN" => "TINYINT",
            "UUID_EXTRACT_VERSION" => IntegerType,
            "ABS" when read.Target is SqlLiteralReader<T> { Value: decimal } => null,
            _ => MeasuredType(name, SqlCast.ScalarDeclaration(read)),
        };

    /// <summary>Resolves unary functions whose result depends on the numeric operand type.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? MeasuredType(string name, string? type) => name switch
    {
        "BIT_COUNT" => CountType(type),
        "ABS" => NumericType(name, type),
        _ => IsDirectional(name) ? NumericType(name, type) : null,
    };

    /// <summary>Recognizes operations that round to an integral value.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Whether directional rounding applies.</returns>
    private static bool IsDirectional(string name) => name is "CEIL" or "CEILING" or "FLOOR" or "EVEN";

    /// <summary>Resolves numeric results outside the preserved domains.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="type">Input declaration.</param>
    /// <returns>The numeric result declaration.</returns>
    private static string? NumericType(string name, string? type)
    {
        if (type == "UBIGINT" || SqlFinite.IsFloating(type))
        {
            return type;
        }

        return SqlIntegerMath.KnownInteger(type) ? "DOUBLE" : SqlPrecision.DecimalResult(type, name == "ABS");
    }

    /// <summary>Resolves the population count carrier.</summary>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Count declaration.</returns>
    private static string? CountType(string? type) =>
        type switch
        {
            "BIT" => "BIGINT",
            "HUGEINT" or "UHUGEINT" => "SMALLINT",
            "BIGNUM" => IntegerType,
            var input => SqlIntegerMath.KnownInteger(input) ? "TINYINT" : null,
        };

    /// <summary>Returns the declaration when the operation preserves the numeric carrier.</summary>
    /// <param name="name">Normalized operation.</param>
    /// <param name="type">Declared input.</param>
    /// <returns>Preserved declaration if known.</returns>
    private static string? PreservedType(string name, string? type) =>
        type is "UHUGEINT" or "BIGNUM" or "BIGINT" or "HUGEINT" || (name == "ABS" ? type == IntegerType : type == "UBIGINT")
            || ((name is "ABS" or "EVEN") && SqlFinite.IsFloating(type))
            ? type
            : null;
}
