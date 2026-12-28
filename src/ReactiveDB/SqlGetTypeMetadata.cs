// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Attaches expression declarations while binding logical type inspection operands.</summary>
internal static class SqlGetTypeMetadata
{
    /// <summary>Canonical double precision declaration.</summary>
    private const string DoubleName = "DOUBLE";

    /// <summary>Radix of a fixed-point descriptor.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Declaration of an untyped null operand.</summary>
    private const string Untyped = "NULL";

    /// <summary>Retains known volatile function result types without invoking their readers.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="reader">Bound function.</param>
    /// <returns>Reader with available metadata.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Func<T, object?> Function<T>(string name, Func<T, object?> reader) =>
        SqlDeclaredReader<T>.Bind(reader, name switch
        {
            "RANDOM" => DoubleName,
            "UUID" or "UUIDV4" or "UUIDV7" or "GEN_RANDOM_UUID" => "UUID",
            _ => SqlCastReader<T>.TypeOf(reader.Target),
        });

    /// <summary>Infers numeric operator declarations from their bound operands.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Operator.</param>
    /// <param name="reader">Bound calculation.</param>
    /// <param name="inspection">Whether to retain other numeric declarations for type inspection.</param>
    /// <returns>Calculation with numeric metadata when available.</returns>
    internal static Func<T, object?> Binary<T>(Func<T, object?> left, Func<T, object?> right, string operation, Func<T, object?> reader, bool inspection)
    {
        if (!TryDeclarations(left, right, out var first, out var second))
        {
            return reader;
        }

        if (OperatorType(first, second, operation) is { } result)
        {
            return BindOperator(reader, result, inspection);
        }

        if (!inspection && !SupportsDecimal(first, second, operation))
        {
            return reader;
        }

        var common = SqlSetType.Common(first, second);
        if (common is null || SqlTypeInfo.Describe(common).Radix is null)
        {
            return reader;
        }

        var exact = SqlTypeInfo.Describe(common).Radix == DecimalRadix;
        if (!inspection && !exact)
        {
            return reader;
        }

        var declaration = Numeric(first, second, common, operation, inspection);
        var bound = exact ? BindDecimal(left, right, operation, reader, declaration, first, second) : reader;
        return SqlDeclaredReader<T>.Bind(bound, declaration);
    }

    /// <summary>Derives a fixed-point result for operands that are typed only as projections.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Operator token.</param>
    /// <returns>Result declaration.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string DecimalResult(string first, string second, string operation) =>
        Numeric(first, second, SqlSetType.Common(first, second)!, operation, inspection: false);

    /// <summary>Recognizes scalar decimal declarations and their numeric alias.</summary>
    /// <param name="declaration">Bound type spelling.</param>
    /// <returns>Whether the declaration names a scalar decimal.</returns>
    internal static bool IsDecimal(string declaration)
    {
        var type = declaration.AsSpan().Trim();
        if (type.EndsWith("]", StringComparison.Ordinal))
        {
            return false;
        }

        var parameter = type.IndexOf('(');
        var name = (parameter < 0 ? type : type[..parameter]).TrimEnd();
        return name.Equals("DECIMAL", StringComparison.OrdinalIgnoreCase) || name.Equals("NUMERIC", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Preserves the original arithmetic reader for batch planning and lazy alternatives.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="reader">Bound calculation.</param>
    /// <param name="result">Projection type.</param>
    /// <param name="inspection">Whether a containing expression needs the result during binding.</param>
    /// <returns>Calculation with projection metadata.</returns>
    private static Func<T, object?> BindOperator<T>(Func<T, object?> reader, string result, bool inspection)
    {
        if (inspection)
        {
            return SqlDeclaredReader<T>.Bind(reader, result);
        }

        if (reader.Target is SqlBinaryReader<T> binary)
        {
            binary.ResultType = result;
            return reader;
        }

        return SqlProjectionReader<T>.Bind(reader, result);
    }

    /// <summary>Determines stable quotient and bit operation result types.</summary>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <param name="operation">Selected operator.</param>
    /// <returns>Declaration for the corresponding numeric kernel.</returns>
    private static string? OperatorType(string first, string second, string operation) => operation switch
    {
        "/" when NumericOperand(first) && NumericOperand(second) => DoubleName,
        "//" or "%" when first == second && SqlFinite.IsFloating(first) => first,
        "//" or "%" or "&" or "|" or "XOR" when first == second && SqlIntegerMath.KnownInteger(first) => first,
        _ => null,
    };

    /// <summary>Identifies operands of ordinary floating division.</summary>
    /// <param name="type">Bound operand declaration.</param>
    /// <returns>Whether division has a known numeric result.</returns>
    private static bool NumericOperand(string type) => SqlIntegerMath.KnownInteger(type) || SqlFinite.IsFloating(type) || IsDecimal(type);

    /// <summary>Reads both operand declarations, giving an untyped null the other operand's declaration as an implicit cast would.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="first">Left declaration.</param>
    /// <param name="second">Right declaration.</param>
    /// <returns>Whether at least one operand has a known non-null declaration and the other is known.</returns>
    private static bool TryDeclarations<T>(
        Func<T, object?> left,
        Func<T, object?> right,
        [NotNullWhen(true)] out string? first,
        [NotNullWhen(true)] out string? second)
    {
        first = SqlTypeInspection.Declaration(left);
        second = SqlTypeInspection.Declaration(right);
        if (first is null || second is null || (first == Untyped && second == Untyped))
        {
            return false;
        }

        (first, second) = (first == Untyped ? second : first, second == Untyped ? first : second);
        return true;
    }

    /// <summary>Checks whether an operation needs fixed-point binding outside type inspection.</summary>
    /// <param name="first">Left operand declaration.</param>
    /// <param name="second">Right operand declaration.</param>
    /// <param name="operation">SQL operator.</param>
    /// <returns>Whether a decimal operand participates in numeric arithmetic.</returns>
    private static bool SupportsDecimal(string first, string second, string operation) =>
        (IsDecimal(first) || IsDecimal(second)) && operation is "+" or "-" or "*" or "%" or "/" or "//";

    /// <summary>Enforces bound precision and scale for operations in the extended decimal domain.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">SQL operator.</param>
    /// <param name="reader">Calculation for legacy and approximate operations.</param>
    /// <param name="declaration">Result declaration.</param>
    /// <param name="first">Left operand declaration.</param>
    /// <param name="second">Right operand declaration.</param>
    /// <returns>Calculation retaining the selected numeric domain.</returns>
    private static Func<T, object?> BindDecimal<T>(Func<T, object?> left, Func<T, object?> right, string operation, Func<T, object?> reader, string declaration, string first, string second)
    {
        if (operation is not ("+" or "-" or "*" or "%"))
        {
            return reader;
        }

        var result = SqlTypeInfo.Describe(declaration);
        var strict = SqlStatementLimits.Active.StrictArithmetic;
        return IsWideDecimal(result) || IsWideDecimal(SqlTypeInfo.Describe(first)) || IsWideDecimal(SqlTypeInfo.Describe(second))
            ? row => SqlDecimalMath.Binary(left(row), right(row), operation, result.Precision!.Value, result.Scale, strict)
            : reader;

        static bool IsWideDecimal(in SqlTypeInfo type) => type.Radix == DecimalRadix && type.Precision > SqlExactDecimal.ClrScale;
    }

    /// <summary>Resolves arithmetic result dimensions after numeric promotion.</summary>
    /// <param name="first">First operand declaration.</param>
    /// <param name="second">Second operand declaration.</param>
    /// <param name="common">Promoted numeric declaration.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <param name="inspection">Whether legacy type inspection limits apply.</param>
    /// <returns>Result declaration.</returns>
    private static string Numeric(string first, string second, string common, string operation, bool inspection)
    {
        if (operation is "/" or "^" or "**")
        {
            return DoubleName;
        }

        if (SqlTypeInfo.Describe(common).Radix != DecimalRadix)
        {
            return common;
        }

        if (operation == "//")
        {
            return DoubleName;
        }

        var left = DecimalOperand(first);
        var right = DecimalOperand(second);
        return Decimal(left, right, operation, inspection);
    }

    /// <summary>Maps integral operands to decimal dimensions while retaining fixed point declarations.</summary>
    /// <param name="declaration">Numeric declaration.</param>
    /// <returns>Decimal precision and scale.</returns>
    private static SqlTypeInfo DecimalOperand(string declaration)
    {
        var type = SqlTypeInfo.Describe(declaration);
        return type.Radix == DecimalRadix ? type : SqlTypeInfo.Describe(SqlSetType.Common(declaration, "DECIMAL(1,0)")!);
    }

    /// <summary>Calculates exact decimal arithmetic precision and scale.</summary>
    /// <param name="left">First decimal operand.</param>
    /// <param name="right">Second decimal operand.</param>
    /// <param name="operation">Decimal operator.</param>
    /// <param name="inspection">Whether legacy type inspection limits apply.</param>
    /// <returns>Result declaration.</returns>
    /// <exception cref="FormatException">The exact result scale exceeds the supported domain.</exception>
    private static string Decimal(in SqlTypeInfo left, in SqlTypeInfo right, string operation, bool inspection)
    {
        const int wideBoundary = 18;
        const int maximumPrecision = SqlExactDecimal.MaximumPrecision;
        var maxWidth = Math.Max(left.Precision!.Value, right.Precision!.Value);
        var scale = Math.Max(left.Scale!.Value, right.Scale!.Value);
        var width = Math.Max(maxWidth, Math.Max(left.Precision.Value - left.Scale.Value, right.Precision.Value - right.Scale.Value) + scale);
        if (operation == "*")
        {
            width = left.Precision.Value + right.Precision.Value;
            scale = left.Scale.Value + right.Scale.Value;
        }
        else if (operation != "%")
        {
            width++;
        }

        if (scale > maximumPrecision && inspection && maxWidth <= SqlExactDecimal.ClrScale)
        {
            throw new FormatException("Decimal arithmetic result scale exceeds the supported precision.");
        }

        scale = Math.Min(scale, maximumPrecision);
        if (operation != "%" && maxWidth <= wideBoundary && (operation != "*" || scale < wideBoundary))
        {
            width = Math.Min(width, wideBoundary);
        }

        width = Math.Min(width, maximumPrecision);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL({width},{scale})");
    }
}
