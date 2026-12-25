// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Evaluates bounded SQLite arithmetic for generated expressions.</summary>
internal static class SqliteGeneratedMath
{
    /// <summary>Maximum concatenated UTF-16 character count.</summary>
    internal const int MaximumTextLength = 1024 * 1024;

    /// <summary>Converts real operands to saturated SQLite integers for remainder and bitwise operations.</summary>
    /// <param name="value">Real operand.</param>
    /// <returns>The truncated integer.</returns>
    internal static long Integer(double value)
    {
        if (double.IsNaN(value))
        {
            return 0;
        }

        if (value >= long.MaxValue)
        {
            return long.MaxValue;
        }

        return value <= long.MinValue ? long.MinValue : (long)value;
    }

    /// <summary>Evaluates a supported binary SQLite operator.</summary>
    /// <param name="op">Operator token.</param>
    /// <param name="left">Left SQLite storage value.</param>
    /// <param name="right">Right SQLite storage value.</param>
    /// <returns>The SQLite result, including null for division by zero.</returns>
    /// <exception cref="NotSupportedException">An operator or coercion is unsupported.</exception>
    /// <exception cref="InvalidOperationException">Concatenation exceeds the bounded output limit.</exception>
    internal static object? Binary(string op, object? left, object? right)
    {
        if (SqliteBitwise.IsOperator(op))
        {
            return left is null || right is null ? null : SqliteBitwise.Apply(op, left, right);
        }

        if (!IsArithmeticOrConcat(op))
        {
            throw new NotSupportedException("Unsupported SQLite generated binary operator.");
        }

        if (left is null || right is null)
        {
            return null;
        }

        return op == "||" ? Concatenate(left, right) : Numeric(op, left, right);
    }

    /// <summary>Skips boxing the intermediate integer product in a scale and offset expression.</summary>
    /// <param name="value">Reading.</param>
    /// <param name="scale">Scale factor.</param>
    /// <param name="offset">Additive offset.</param>
    /// <returns>The result with SQLite overflow promotion applied at each operation.</returns>
    internal static object? Scale(object? value, object? scale, object? offset)
    {
        if (value is long reading && scale is long factor && offset is long delta)
        {
            try
            {
                return checked((reading * factor) + delta);
            }
            catch (OverflowException)
            {
                return Binary("+", Integral("*", reading, factor), delta);
            }
        }

        return Binary("+", Binary("*", value, scale), offset);
    }

    /// <summary>Evaluates unary signs with SQLite storage semantics.</summary>
    /// <param name="op">Unary sign.</param>
    /// <param name="value">SQLite storage value.</param>
    /// <returns>The signed value.</returns>
    /// <exception cref="NotSupportedException">The sign or coercion is unsupported.</exception>
    internal static object? Unary(string op, object? value)
    {
        if (op == "+")
        {
            return value;
        }

        if (op == "~")
        {
            return value is null ? null : ~SqliteBitwise.Integer(value);
        }

        if (op != "-")
        {
            throw new NotSupportedException("Unsupported SQLite generated unary operator.");
        }

        return value switch
        {
            null => null,
            long integer when integer == long.MinValue => -(double)integer,
            long integer => (object)(-integer),
            double real => Normalize(-real),
            _ => throw new NotSupportedException("SQLite numeric coercion is unsupported for this storage type.")
        };
    }

    /// <summary>Recognizes arithmetic and concatenation before null propagation.</summary>
    /// <param name="op">Operator token.</param>
    /// <returns>Whether the operator is supported.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsArithmeticOrConcat(string op) => op is "+" or "-" or "*" or "/" or "%" or "||";

    /// <summary>Concatenates supported values within the output limit.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The concatenated text.</returns>
    /// <exception cref="InvalidOperationException">The result exceeds the output budget.</exception>
    private static string Concatenate(object left, object right)
    {
        var first = Text(left);
        var second = Text(right);
        if (first.Length > MaximumTextLength - second.Length)
        {
            throw new InvalidOperationException("SQLite generated text exceeds the output limit.");
        }

        return string.Concat(first, second);
    }

    /// <summary>Dispatches validated numeric storage values.</summary>
    /// <param name="op">Operator.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The numeric result.</returns>
    private static object? Numeric(string op, object left, object right)
    {
        RequireNumber(left);
        RequireNumber(right);
        if (left is long first && right is long second)
        {
            return Integral(op, first, second);
        }

        if (op == "%")
        {
            var dividend = left is long exactLeft ? exactLeft : Integer((double)left);
            var divisor = right is long exactRight ? exactRight : Integer((double)right);
            var remainder = Remainder(dividend, divisor);
            return remainder.HasValue ? (double)remainder.Value : null;
        }

        var firstReal = left is long integerLeft ? integerLeft : (double)left;
        var secondReal = right is long integerRight ? integerRight : (double)right;
        return Real(op, firstReal, secondReal);
    }

    /// <summary>Computes integer arithmetic with overflow promotion.</summary>
    /// <param name="op">Operator.</param>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>The integer or promoted result.</returns>
    private static object? Integral(string op, long left, long right)
    {
        if (op == "%")
        {
            return Remainder(left, right);
        }

        if (op == "/" && right == 0)
        {
            return null;
        }

        try
        {
            return op switch
            {
                "+" => checked(left + right),
                "-" => checked(left - right),
                "*" => checked(left * right),
                _ => left / right
            };
        }
        catch (OverflowException)
        {
            return Real(op, left, right);
        }
    }

    /// <summary>Computes integer remainder without overflow.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <returns>The remainder or null for zero division.</returns>
    private static long? Remainder(long left, long right)
    {
        if (right == 0)
        {
            return null;
        }

        return right == -1 ? 0L : left % right;
    }

    /// <summary>Computes floating arithmetic and SQLite integer-coerced remainder.</summary>
    /// <param name="op">Arithmetic operator.</param>
    /// <param name="left">Left value.</param>
    /// <param name="right">Right value.</param>
    /// <returns>The arithmetic result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double? Real(string op, double left, double right) =>
        Normalize(op switch
        {
            "+" => left + right,
            "-" => left - right,
            "*" => left * right,
            _ => right == 0 ? double.NaN : left / right
        });

    /// <summary>Maps SQLite NaN results to null.</summary>
    /// <param name="value">Floating result.</param>
    /// <returns>The normalized storage value.</returns>
    private static double? Normalize(double value) => double.IsNaN(value) ? null : value;

    /// <summary>Validates supported numeric storage types.</summary>
    /// <param name="value">Operand.</param>
    /// <exception cref="NotSupportedException">Coercion requires unsupported SQLite rules.</exception>
    private static void RequireNumber(object value)
    {
        if (value is not (long or double))
        {
            throw new NotSupportedException("SQLite numeric coercion is unsupported for this storage type.");
        }
    }

    /// <summary>Converts supported concatenation values without unbounded formatting.</summary>
    /// <param name="value">Storage value.</param>
    /// <returns>Text representation.</returns>
    /// <exception cref="NotSupportedException">Exact SQLite text coercion is unsupported.</exception>
    private static string Text(object value) => value switch
    {
        string text => text,
        long integer => integer.ToString(CultureInfo.InvariantCulture),
        _ => throw new NotSupportedException("SQLite text coercion is unsupported for this storage type.")
    };
}
