// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Applies SQL scalar arithmetic with null propagation and numeric promotion.</summary>
internal static class SqlMath
{
    /// <summary>Operands calculated as INTEGER.</summary>
    private static readonly string[] IntegerOperands = ["TINYINT", "SMALLINT", "INTEGER", "UTINYINT", "USMALLINT"];

    /// <summary>Operands calculated as BIGINT.</summary>
    private static readonly string[] BigintOperands = ["BIGINT", "UINTEGER"];

    /// <summary>Combines two scalar operands.</summary>
    /// <param name="left">Left value.</param>
    /// <param name="right">Right value.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>The computed value.</returns>
    internal static object? Binary(object? left, object? right, string operation) =>
        left is null || right is null ? null : operation switch
        {
            "||" => SqlListConcat.Operator(left, right),
            "<->" => SqlVector.Evaluate(left, right, SqlVector.Distance),
            "<=>" => SqlVector.Evaluate(left, right, static (a, b) => 1 - SqlVector.Similarity(a, b)),
            "&&" => SqlListSets.Has(left, right, false),
            "@>" => SqlListSets.Has(left, right, true),
            "<@" => SqlListSets.Has(right, left, true),
            _ when SqlCalendarMath.IsTemporal(left) || SqlCalendarMath.IsTemporal(right) => SqlIntervalScale.Binary(left, right, operation),
            _ => Numeric(left, right, operation),
        };

    /// <summary>Retains text concatenation declarations and operand comparison policies.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="reader">Existing concatenation kernel.</param>
    /// <returns>The kernel with available scalar text metadata.</returns>
    internal static Func<T, object?> Concatenation<T>(Func<T, object?> left, Func<T, object?> right, Func<T, object?> reader)
    {
        var first = SqlTypeInspection.Declaration(left);
        var second = SqlTypeInspection.Declaration(right);
        if (!IsScalarTextOperand(first) || !IsScalarTextOperand(second))
        {
            return reader;
        }

        var leftPolicy = SqlCollatedReader<T>.Policy(left);
        var rightPolicy = SqlCollatedReader<T>.Policy(right);
        var declared = SqlDeclaredReader<T>.Bind(reader, "VARCHAR");
        return leftPolicy is null && rightPolicy is null
            ? declared
            : SqlCollatedReader<T>.Attach(declared, SqlCollation.Resolve(leftPolicy, rightPolicy));
    }

    /// <summary>Gets the declaration that matches the width chosen for integer arithmetic.</summary>
    /// <param name="left">First operand declaration.</param>
    /// <param name="right">Second operand declaration.</param>
    /// <returns>INTEGER or BIGINT, or null when another numeric domain can apply.</returns>
    internal static string? IntegralType(string? left, string? right)
    {
        var first = Width(left);
        var second = Width(right);
        if (first is null || second is null)
        {
            return null;
        }

        return first == second ? first : "BIGINT";

        static string? Width(string? type)
        {
            if (Array.IndexOf(IntegerOperands, type) >= 0)
            {
                return "INTEGER";
            }

            return Array.IndexOf(BigintOperands, type) >= 0 ? "BIGINT" : null;
        }
    }

    /// <summary>Negates an interval or a numeric value, preserving nulls.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Negated value.</returns>
    internal static object? Negate(object? value) => value switch
    {
        sbyte number when number != sbyte.MinValue => (object)(sbyte)-number,
        short number when number != short.MinValue => (object)(short)-number,
        Interval interval => SqlIntervalScale.Negate(interval),
        ExactDecimal number => new ExactDecimal(-number.Coefficient, number.Scale),
        float number => (object)BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(number) ^ int.MinValue),
        double number => (object)BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(number) ^ long.MinValue),
        _ => Binary(0, value, "-"),
    };

    /// <summary>Formats a scalar with invariant numeric conventions.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Text representation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Text(object? value)
    {
        if (value is null or string)
        {
            return (string?)value ?? string.Empty;
        }

        return value is SqlMap or IReadOnlyDictionary<string, object?> or IReadOnlyList<object?> ? SqlNestedText.Format(value) : ScalarText(value);
    }

    /// <summary>Formats a value that is not text and has no elements, in the same form as a cast to VARCHAR.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Text representation.</returns>
    private static string? ScalarText(object value) =>
        value switch
        {
            bool truth => truth ? "true" : "false",
            double real => SqlRealNumber.Text(real),
            DateOnly or TimeOnly or DateTime or DateTimeOffset => SqlTemporal.Format(value),
            _ => SqlSessionZone.For(value) is { } zone ? zone.Format(value) : Convert.ToString(value, CultureInfo.InvariantCulture),
        };

    /// <summary>Recognizes known scalar operands whose concatenation produces text.</summary>
    /// <param name="declaration">Known operand declaration.</param>
    /// <returns>Whether the operand excludes list and binary concatenation.</returns>
    private static bool IsScalarTextOperand(string? declaration) =>
        declaration is not null && declaration != "BLOB" && !declaration.EndsWith(']') && !declaration.StartsWith("STRUCT", StringComparison.OrdinalIgnoreCase);

    /// <summary>Applies promoted numeric arithmetic.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Numeric result.</returns>
    private static object? Numeric(object left, object right, string operation)
    {
        if (left is BigInteger or UInt128 || right is BigInteger or UInt128)
        {
            return SqlBigNumber.Binary(left, right, operation);
        }

        if (operation is not ("//" or "%"))
        {
            return Promoted(left, right, operation);
        }

        if (SqlQuotient.SameWidth(left, right))
        {
            return SqlQuotient.Exact(left, right, operation);
        }

        return SqlQuotient.IsNull(left, right) ? null : Promoted(left, right, operation);
    }

    /// <summary>Applies arithmetic after handling exact integer division and null divisors.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>Numeric result.</returns>
    private static object Promoted(object left, object right, string operation)
    {
        if (left is ExactDecimal || right is ExactDecimal)
        {
            return operation is "/" or "//" || Floating(left) || Floating(right)
                ? Apply(SqlWideMath.ToDouble(left), SqlWideMath.ToDouble(right), operation)
                : SqlDecimalMath.Binary(left, right, operation)!;
        }

        return left is Int128 || right is Int128 ? SqlWideMath.Binary(left, right, operation) : PromotedOrdinary(left, right, operation);
    }

    /// <summary>Promotes operands in the ordinary CLR numeric domains.</summary>
    /// <param name="left">First numeric operand.</param>
    /// <param name="right">Second numeric operand.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>Computed numeric value.</returns>
    private static object PromotedOrdinary(object left, object right, string operation)
    {
        if (operation == "/" || Floating(left) || Floating(right))
        {
            return Apply(SqlWideMath.ToDouble(left), SqlWideMath.ToDouble(right), operation);
        }

        if (Wide(left) || Wide(right))
        {
            return operation == "//"
                ? (object)(SqlWideMath.ToDouble(left) / SqlWideMath.ToDouble(right))
                : DecimalArithmetic(left, right, operation);
        }

        return Integral(left, right, operation);
    }

    /// <summary>Uses the exact fixed-point kernel only when an operand is a decimal.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Bound arithmetic operator.</param>
    /// <returns>Decimal arithmetic result.</returns>
    private static object DecimalArithmetic(object left, object right, string operation) =>
        left is not decimal && right is not decimal
            ? Apply(Convert.ToDecimal(left, CultureInfo.InvariantCulture), Convert.ToDecimal(right, CultureInfo.InvariantCulture), operation)
            : SqlDecimalMath.Binary(left, right, operation)!;

    /// <summary>Chooses the signed integer width.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>The computed integer.</returns>
    private static object Integral(object left, object right, string operation)
    {
        var culture = CultureInfo.InvariantCulture;
        return left is long or uint || right is long or uint
            ? (object)Signed(Convert.ToInt64(left, culture), Convert.ToInt64(right, culture), operation)
            : Signed(Convert.ToInt32(left, culture), Convert.ToInt32(right, culture), operation);

        static T Signed<T>(T dividend, T divisor, string op)
            where T : IBinaryInteger<T> =>
            op == "%" && divisor == -T.One ? T.Zero : Apply(dividend, divisor, op);
    }

    /// <summary>Identifies binary floating point values.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether double arithmetic is needed.</returns>
    private static bool Floating(object value) => value is float or double;

    /// <summary>Identifies operands requiring decimal precision.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether decimal arithmetic is needed.</returns>
    private static bool Wide(object value) => value is decimal or ulong;

    /// <summary>Evaluates a typed arithmetic operation.</summary>
    /// <typeparam name="T">Promoted numeric type.</typeparam>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Bound operator.</param>
    /// <returns>Arithmetic result.</returns>
    private static T Apply<T>(T left, T right, string operation)
        where T : INumber<T> => operation switch
        {
            "+" => checked(left + right),
            "-" => checked(left - right),
            "*" => checked(left * right),
            "%" => left % right,
            _ => left / right,
        };
}
