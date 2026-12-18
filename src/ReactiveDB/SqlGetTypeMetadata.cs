// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Attaches expression declarations while binding logical type inspection operands.</summary>
internal static class SqlGetTypeMetadata
{
    /// <summary>Canonical double precision declaration.</summary>
    private const string DoubleName = "DOUBLE";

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
    /// <returns>Calculation with numeric metadata when available.</returns>
    internal static Func<T, object?> Binary<T>(Func<T, object?> left, Func<T, object?> right, string operation, Func<T, object?> reader)
    {
        var first = SqlTypeInspection.Declaration(left);
        var second = SqlTypeInspection.Declaration(right);
        if (first is null || second is null)
        {
            return reader;
        }

        var common = SqlSetType.Common(first, second);
        return common is null || SqlTypeInfo.Describe(common).Radix is null
            ? reader
            : SqlDeclaredReader<T>.Bind(reader, Numeric(first, second, common, operation));
    }

    /// <summary>Resolves arithmetic result dimensions after numeric promotion.</summary>
    /// <param name="first">First operand declaration.</param>
    /// <param name="second">Second operand declaration.</param>
    /// <param name="common">Promoted numeric declaration.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <returns>Result declaration.</returns>
    private static string Numeric(string first, string second, string common, string operation)
    {
        const int decimalRadix = 10;
        if (operation is "/" or "^" or "**")
        {
            return DoubleName;
        }

        if (SqlTypeInfo.Describe(common).Radix != decimalRadix)
        {
            return common;
        }

        if (operation == "//")
        {
            return DoubleName;
        }

        var left = DecimalOperand(first);
        var right = DecimalOperand(second);
        return Decimal(left, right, operation);
    }

    /// <summary>Maps integral operands to decimal dimensions while retaining fixed point declarations.</summary>
    /// <param name="declaration">Numeric declaration.</param>
    /// <returns>Decimal precision and scale.</returns>
    private static SqlTypeInfo DecimalOperand(string declaration)
    {
        const int decimalRadix = 10;
        var type = SqlTypeInfo.Describe(declaration);
        return type.Radix == decimalRadix ? type : SqlTypeInfo.Describe(SqlSetType.Common(declaration, "DECIMAL(1,0)")!);
    }

    /// <summary>Calculates exact decimal arithmetic precision and scale.</summary>
    /// <param name="left">First decimal operand.</param>
    /// <param name="right">Second decimal operand.</param>
    /// <param name="operation">Decimal operator.</param>
    /// <returns>Result declaration.</returns>
    /// <exception cref="FormatException">The exact result scale exceeds the supported domain.</exception>
    private static string Decimal(in SqlTypeInfo left, in SqlTypeInfo right, string operation)
    {
        const int wideBoundary = 18;
        const int maximumPrecision = 38;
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

        if (scale > maximumPrecision)
        {
            throw new FormatException("Decimal arithmetic result scale exceeds the supported precision.");
        }

        if (operation != "%" && maxWidth <= wideBoundary && (operation != "*" || scale < wideBoundary))
        {
            width = Math.Min(width, wideBoundary);
        }

        width = Math.Min(width, maximumPrecision);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL({width},{scale})");
    }
}
