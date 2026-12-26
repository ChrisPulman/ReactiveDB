// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Binds quotient and remainder scalar aliases.</summary>
internal static class SqlQuotient
{
    /// <summary>Integer division alias.</summary>
    private const string Divide = "DIVIDE";

    /// <summary>Identifies operands that require no type promotion.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <returns>Whether the original width can be used directly.</returns>
    internal static bool SameWidth(object left, object right) =>
        left.GetType() == right.GetType() && left is not (decimal or ExactDecimal or double);

    /// <summary>Divides like-typed operands without widening or a floating-point intermediate.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Result in the original width, or null for a zero integer divisor.</returns>
    /// <exception cref="FormatException">An operand is not numeric.</exception>
    internal static object? Exact(object left, object right, string operation) => left switch
    {
        int n => Compute(n, (int)right, operation),
        float n => operation == "//" ? n / (float)right : n % (float)right,
        long n => Compute(n, (long)right, operation),
        sbyte n => Compute(n, (sbyte)right, operation),
        byte n => Compute(n, (byte)right, operation),
        short n => Compute(n, (short)right, operation),
        ushort n => Compute(n, (ushort)right, operation),
        uint n => Compute(n, (uint)right, operation),
        ulong n => Compute(n, (ulong)right, operation),
        Int128 n => Compute(n, (Int128)right, operation),
        _ => throw new FormatException("Division requires numeric operands."),
    };

    /// <summary>Detects a null-producing exact division by zero.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <returns>Whether the result is null.</returns>
    internal static bool IsNull(object left, object right) =>
        left is not (float or double) && right is not (float or double)
        && (right switch
        {
            Int128 wide => wide == 0,
            ExactDecimal exact => exact.Coefficient == 0,
            _ => Convert.ToDecimal(right, System.Globalization.CultureInfo.InvariantCulture) == 0,
        });

    /// <summary>Resolves binary numeric aliases.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>A bound reader, or null for other functions.</returns>
    /// <exception cref="FormatException">The argument count is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not (Divide or "MOD" or "FDIV" or "FMOD"))
        {
            return null;
        }

        if (args.Count != 2)
        {
            throw new FormatException($"{name} requires two arguments.");
        }

        if (name is not (Divide or "MOD"))
        {
            var type = FloatingType(SqlCast.ScalarDeclaration(args[0]), SqlCast.ScalarDeclaration(args[1]));
            var limits = SqlStatementLimits.Active;
            return SqlDeclaredReader<T>.Bind(row => Evaluate(name, args[0](row), args[1](row), limits), type);
        }

        var expression = new SqlBinaryReader<T>(args[0], args[1], name == Divide ? "//" : "%");
        return SqlGetTypeMetadata.Binary(args[0], args[1], expression.Operation, expression.ReadQuotient, inspection: false);
    }

    /// <summary>Checks zero divisors in the numeric domain selected for the operation.</summary>
    /// <param name="name">Operator or floating function.</param>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <param name="limits">Settings at binding.</param>
    /// <exception cref="DivideByZeroException">The selected mode rejects the divisor.</exception>
    internal static void Validate(string name, object left, object right, SqlStatementLimits limits)
    {
        var reject = name switch
        {
            "//" when limits.StrictArithmetic => true,
            "//" or "%" when left is not (float or double) && right is not (float or double) => limits.StrictArithmetic,
            _ => !limits.IeeeFloatingPointOps,
        };
        if (reject && SqlWideMath.ToDouble(right) == 0)
        {
            throw new DivideByZeroException();
        }
    }

    /// <summary>Computes the selected quotient or remainder.</summary>
    /// <param name="name">Binary operator or floating function name.</param>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <param name="limits">Settings at binding.</param>
    /// <returns>Computed numeric value.</returns>
    /// <exception cref="FormatException">An operand is not numeric.</exception>
    internal static object? Evaluate(string name, object? left, object? right, SqlStatementLimits limits)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (!SqlComparison.IsNumber(left) || !SqlComparison.IsNumber(right))
        {
            throw new FormatException("Quotients require numeric arguments.");
        }

        Validate(name, left, right, limits);
        return name is "//" or "%" ? SqlMath.Binary(left, right, name) : Floating(name, left, right);
    }

    /// <summary>Resolves precision without evaluating either operand.</summary>
    /// <param name="left">Dividend declaration.</param>
    /// <param name="right">Divisor declaration.</param>
    /// <returns>Floating declaration for statically typed inputs.</returns>
    private static string? FloatingType(string? left, string? right) => (left, right) switch
    {
        (null, _) or (_, null) => null,
        ("DOUBLE", _) or (_, "DOUBLE") => "DOUBLE",
        ("REAL", _) or (_, "REAL") => "FLOAT",
        _ => "DOUBLE",
    };

    /// <summary>Applies floor division or a divisor-signed remainder.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <returns>Floating result.</returns>
    private static object Floating(string name, object left, object right)
    {
        var a = SqlWideMath.ToDouble(left);
        var b = SqlWideMath.ToDouble(right);
        if (left is not double && right is not double && (left is float || right is float))
        {
            var dividend = (float)a;
            var divisor = (float)b;
            return name == "FDIV" ? MathF.Floor(dividend / divisor) : Remainder(dividend, divisor);
        }

        return name == "FDIV" ? Math.Floor(a / b) : Remainder(a, b);
    }

    /// <summary>Handles zero and the signed minimum remainder without overflowing division.</summary>
    /// <typeparam name="T">Original integer width.</typeparam>
    /// <param name="a">Dividend.</param>
    /// <param name="b">Divisor.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Exact quotient or remainder.</returns>
    /// <exception cref="OverflowException">The signed quotient is outside the operand width.</exception>
    private static object? Compute<T>(T a, T b, string operation)
        where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        if (T.IsZero(b))
        {
            return null;
        }

        if (operation == "//")
        {
            if (a == T.MinValue && T.IsNegative(b) && b == -T.One)
            {
                throw new OverflowException();
            }

            return checked(a / b);
        }

        return T.IsNegative(b) && b == -T.One ? T.Zero : a % b;
    }

    /// <summary>Computes a remainder with the divisor sign.</summary>
    /// <typeparam name="T">Floating-point precision.</typeparam>
    /// <param name="a">Dividend.</param>
    /// <param name="b">Divisor.</param>
    /// <returns>Floored remainder.</returns>
    private static T Remainder<T>(T a, T b)
        where T : IFloatingPointIeee754<T>
    {
        var result = a % b;
        if (T.IsZero(result))
        {
            return T.Zero;
        }

        return (result < T.Zero) != (b < T.Zero) ? result + b : result;
    }
}
