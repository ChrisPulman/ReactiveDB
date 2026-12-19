// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact fixed-point arithmetic and explicit decimal division.</summary>
internal static class SqlDecimalMath
{
    /// <summary>Diagnostic for an invalid decimal division scale.</summary>
    internal const string ScaleError = "DECIMAL_DIVISION scale must be a constant integer between 0 and 38.";

    /// <summary>Evaluates decimal operators without narrowing the intermediate coefficient.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="operation">Bound decimal operator.</param>
    /// <param name="precision">Result precision.</param>
    /// <param name="scale">Result scale or null to derive it from operand values.</param>
    /// <returns>Exact result, propagating SQL nulls.</returns>
    /// <exception cref="InvalidOperationException">Unsupported operator.</exception>
    internal static object? Binary(object? left, object? right, string operation, int precision = SqlExactDecimal.MaximumPrecision, int? scale = null)
    {
        if (left is null || right is null)
        {
            return null;
        }

        var (a, aScale) = SqlExactDecimal.Parts(left);
        var (b, bScale) = SqlExactDecimal.Parts(right);
        var commonScale = operation == "*" ? aScale + bScale : Math.Max(aScale, bScale);
        var resultScale = scale ?? Math.Min(commonScale, SqlExactDecimal.MaximumPrecision);
        if (operation == "*")
        {
            return Result(a * b);
        }

        a = SqlExactDecimal.Rescale(a, aScale, commonScale);
        b = SqlExactDecimal.Rescale(b, bScale, commonScale);
        return operation switch
        {
            "+" => Result(a + b),
            "-" => Result(a - b),
            "%" => b.IsZero ? null : Result(a % b),
            _ => throw new InvalidOperationException("Unsupported fixed-point operator."),
        };

        object Result(BigInteger coefficient) =>
            SqlExactDecimal.CheckedBox(SqlExactDecimal.Rescale(coefficient, commonScale, resultScale), resultScale, precision);
    }

    /// <summary>Binds exact decimal division and its constant result scale.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">SQL function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Bound division reader or null for a different function.</returns>
    /// <exception cref="FormatException">Invalid function arity or scale.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "DECIMAL_DIVISION")
        {
            return null;
        }

        const int pair = 2;
        const int defaultScale = 6;
        if (args.Count is < pair or > pair + 1)
        {
            throw new FormatException("DECIMAL_DIVISION requires two operands and an optional constant scale.");
        }

        var scale = defaultScale;
        if (args.Count > pair && (args[pair].Target is not SqlLiteralReader<T> { Value: { } literal } || !TryReadScale(literal, out scale)))
        {
            throw new FormatException(ScaleError);
        }

        return SqlDeclaredReader<T>.Bind(row => Divide(args[0](row), args[1](row), scale), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"DECIMAL(38,{scale})"));
    }

    /// <summary>Rounds in the coefficient domain, including positions left of the decimal point.</summary>
    /// <param name="number">Exact operand.</param>
    /// <param name="precision">Requested rounding position.</param>
    /// <param name="mode">Rule for rounding discarded digits.</param>
    /// <returns>Rounded fixed-point value.</returns>
    internal static object Round(SqlExactDecimal number, int precision, MidpointRounding mode)
    {
        if (precision >= number.Scale)
        {
            return number;
        }

        var coefficient = SqlExactDecimal.Rescale(number.Coefficient, number.Scale, precision, mode);
        var scale = Math.Max(0, precision);
        return SqlExactDecimal.CheckedBox(SqlExactDecimal.Rescale(coefficient, precision, scale), scale);
    }

    /// <summary>Reads a scale already bound as a constant integer expression.</summary>
    /// <param name="value">Bound constant.</param>
    /// <param name="scale">Resulting fractional digit count.</param>
    /// <returns>Whether the value is integral and in the supported scale range.</returns>
    private static bool TryReadScale(object value, out int scale)
    {
        scale = -1;
        if (!IsExact(value) || value is decimal or SqlExactDecimal)
        {
            return false;
        }

        var integer = SqlWideMath.Integer(value);
        if (integer < 0 || integer > SqlExactDecimal.MaximumPrecision)
        {
            return false;
        }

        scale = (int)integer;
        return true;
    }

    /// <summary>Computes a scaled quotient with one half-even rounding step.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <param name="scale">Result fractional scale.</param>
    /// <returns>Exact quotient or SQL null.</returns>
    /// <exception cref="FormatException">An operand lacks an exact coefficient.</exception>
    /// <exception cref="DivideByZeroException">The divisor is zero.</exception>
    private static object? Divide(object? left, object? right, int scale)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (!IsExact(left) || !IsExact(right))
        {
            throw new FormatException("DECIMAL_DIVISION requires decimal or integral operands.");
        }

        var (a, aScale) = SqlExactDecimal.Parts(left);
        var (b, bScale) = SqlExactDecimal.Parts(right);
        if (b.IsZero)
        {
            throw new DivideByZeroException("DECIMAL_DIVISION divisor cannot be zero.");
        }

        var shift = scale + bScale - aScale;
        if (shift >= 0)
        {
            a *= SqlExactDecimal.Power(shift);
        }
        else
        {
            b *= SqlExactDecimal.Power(-shift);
        }

        return SqlExactDecimal.CheckedBox(SqlExactDecimal.Divide(a, b, MidpointRounding.ToEven), scale);
    }

    /// <summary>Checks whether a value has an exact coefficient.</summary>
    /// <param name="value">Candidate input.</param>
    /// <returns>Whether the value is decimal or integral.</returns>
    private static bool IsExact(object value) => value is not (float or double) && SqlComparison.IsNumber(value);
}
