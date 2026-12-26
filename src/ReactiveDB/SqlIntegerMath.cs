// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Checked integral arithmetic functions.</summary>
internal static class SqlIntegerMath
{
    /// <summary>Factorial operation name.</summary>
    private const string FactorialName = "FACTORIAL";

    /// <summary>Binomial operation name.</summary>
    private const string BinomialName = "BINOM";

    /// <summary>Extended integer declaration.</summary>
    private const string BigNumberType = "BIGNUM";

    /// <summary>Unsigned wide integer declaration.</summary>
    private const string UnsignedWideType = "UHUGEINT";

    /// <summary>Signed wide integer declaration.</summary>
    private const string WideType = "HUGEINT";

    /// <summary>Integer declarations with stable runtime representations.</summary>
    private static readonly HashSet<string> IntegerTypes = ["TINYINT", "SMALLINT", "INTEGER", "BIGINT", "UTINYINT", "USMALLINT", "UINTEGER", "UBIGINT", WideType, UnsignedWideType, BigNumberType];

    /// <summary>All factorials representable by the signed 128-bit result type.</summary>
    private static readonly object[] Factorials = CreateFactorials();

    /// <summary>Binds number-theoretic functions.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Bound function or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        var factorial = name == FactorialName;
        if (!IsIntegerFunction(name))
        {
            return SqlBitStrings.Bind(name, args);
        }

        const int pair = 2;
        if (args.Count != (factorial ? 1 : pair))
        {
            throw new FormatException("Invalid integer function arity.");
        }

        if (factorial)
        {
            return SqlDeclaredReader<T>.Bind(row => Factorial(args[0](row)), ResultType(name, args));
        }

        var lcm = name is "LCM" or "LEAST_COMMON_MULTIPLE";
        Func<T, object?> read = name == BinomialName
            ? row => SqlBinomial.Calculate(args[0](row), args[1](row))
            : row => Binary(args[0](row), args[1](row), lcm);
        return SqlDeclaredReader<T>.Bind(read, ResultType(name, args));
    }

    /// <summary>Computes factorial within signed 128-bit range.</summary>
    /// <param name="value">Integer operand.</param>
    /// <returns>Factorial or null.</returns>
    /// <exception cref="OverflowException">Factorial exceeds the supported range.</exception>
    internal static object? Factorial(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is BigInteger or UInt128)
        {
            return SqlExtendedFactorial.Calculate(SqlBigNumber.Integer(value));
        }

        var number = Integer(value);
        if (number < 0 || number >= Factorials.Length)
        {
            throw new OverflowException("Factorial exceeds signed 128-bit range.");
        }

        return Factorials[(int)number];
    }

    /// <summary>Recognizes exact integer declarations with predictable runtime representations.</summary>
    /// <param name="declaration">Operand SQL declaration.</param>
    /// <returns>Whether the declaration is a supported integer type.</returns>
    internal static bool KnownInteger(string? declaration) => declaration is not null && IntegerTypes.Contains(declaration);

    /// <summary>Determines stable result widths from known integer operand declarations.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Integer operation.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>A proven result declaration, or null for dynamic operands.</returns>
    internal static string? ResultType<T>(string name, List<Func<T, object?>> args)
    {
        var first = SqlCast.ScalarDeclaration(args[0]);
        var second = args.Count == 1 ? first : SqlCast.ScalarDeclaration(args[1]);
        if (!KnownInteger(first) || !KnownInteger(second))
        {
            return null;
        }

        if (name == FactorialName)
        {
            return Extended(first) ? BigNumberType : WideType;
        }

        return BinaryType(name, first!, second!);
    }

    /// <summary>Determines a result declaration for two known integer operands.</summary>
    /// <param name="name">Operation name.</param>
    /// <param name="first">First declaration.</param>
    /// <param name="second">Second declaration.</param>
    /// <returns>The runtime result declaration.</returns>
    private static string BinaryType(string name, string first, string second)
    {
        if (name != BinomialName && first == UnsignedWideType && second == UnsignedWideType)
        {
            return UnsignedWideType;
        }

        if (Extended(first) || Extended(second))
        {
            return BigNumberType;
        }

        return name == BinomialName || first == WideType || second == WideType ? WideType : "BIGINT";
    }

    /// <summary>Recognizes declarations using extended arithmetic.</summary>
    /// <param name="declaration">Known integer declaration.</param>
    /// <returns>Whether runtime dispatch uses extended integers.</returns>
    private static bool Extended(string? declaration) => declaration is BigNumberType or UnsignedWideType;

    /// <summary>Identifies integral arithmetic names.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether the name is handled here.</returns>
    private static bool IsIntegerFunction(string name) => name is FactorialName or BinomialName or "GCD" or "LCM" or "GREATEST_COMMON_DIVISOR" or "LEAST_COMMON_MULTIPLE";

    /// <summary>Boxes each immutable factorial once for reuse across rows.</summary>
    /// <returns>Values from zero factorial through 33 factorial.</returns>
    private static object[] CreateFactorials()
    {
        const int maximum = 33;
        var values = new object[maximum + 1];
        Int128 result = 1;
        values[0] = result;
        for (var i = 1; i <= maximum; i++)
        {
            result = checked(result * i);
            values[i] = result;
        }

        return values;
    }

    /// <summary>Computes positive gcd or lcm with checked result width.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="lcm">Select least common multiple.</param>
    /// <returns>Signed 64-bit or 128-bit result.</returns>
    private static object? Binary(object? left, object? right, bool lcm)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (left is UInt128 first && right is UInt128 second)
        {
            return Unsigned(first, second, lcm);
        }

        if (SqlBigNumber.IsExtended(left) || SqlBigNumber.IsExtended(right))
        {
            return SqlExtendedDivisors.Calculate(left, right, lcm);
        }

        var result = Unsigned(Magnitude(Integer(left)), Magnitude(Integer(right)), lcm);
        return left is Int128 || right is Int128 ? (object)checked((Int128)result) : checked((long)result);
    }

    /// <summary>Computes a nonnegative divisor or multiple at native unsigned width.</summary>
    /// <param name="a">First magnitude.</param>
    /// <param name="b">Second magnitude.</param>
    /// <param name="lcm">Whether to return the least common multiple.</param>
    /// <returns>Exact nonnegative result.</returns>
    private static UInt128 Unsigned(UInt128 a, UInt128 b, bool lcm)
    {
        var x = a;
        var y = b;
        while (y != 0)
        {
            var remainder = x % y;
            x = y;
            y = remainder;
        }

        var multiple = !lcm || x == 0 ? 0 : checked((a / x) * b);
        return lcm ? multiple : x;
    }

    /// <summary>Computes magnitude without overflowing signed minimum.</summary>
    /// <param name="value">Integer.</param>
    /// <returns>Unsigned magnitude.</returns>
    private static UInt128 Magnitude(Int128 value) => value < 0 ? (UInt128)(-(value + 1)) + 1 : (UInt128)value;

    /// <summary>Validates and converts an exact integer.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Integer.</returns>
    /// <exception cref="FormatException">Nonintegral input.</exception>
    private static Int128 Integer(object value)
    {
        if (value is Int128 wide)
        {
            return wide;
        }

        var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        return number == decimal.Truncate(number) ? checked((Int128)number) : throw new FormatException("Expected an integer.");
    }
}
