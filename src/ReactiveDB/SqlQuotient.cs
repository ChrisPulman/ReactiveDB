// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds quotient and remainder scalar aliases.</summary>
internal static class SqlQuotient
{
    /// <summary>Integer division alias.</summary>
    private const string Divide = "DIVIDE";

    /// <summary>Detects a null-producing exact division by zero.</summary>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <param name="operation">Operator.</param>
    /// <returns>Whether the result is null.</returns>
    internal static bool IsNull(object left, object right, string operation) =>
        operation is "//" or "%" && left is not (float or double) && right is not (float or double)
        && (right is Int128 wide ? wide == 0 : Convert.ToDecimal(right, System.Globalization.CultureInfo.InvariantCulture) == 0);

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

        return row => Evaluate(name, args[0](row), args[1](row));
    }

    /// <summary>Computes the selected quotient or remainder.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="left">Dividend.</param>
    /// <param name="right">Divisor.</param>
    /// <returns>Computed numeric value.</returns>
    /// <exception cref="FormatException">An operand is not numeric.</exception>
    private static object? Evaluate(string name, object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (!SqlComparison.IsNumber(left) || !SqlComparison.IsNumber(right))
        {
            throw new FormatException("Quotients require numeric arguments.");
        }

        if (name is Divide or "MOD")
        {
            return SqlMath.Binary(left, right, name == Divide ? "//" : "%");
        }

        var a = SqlWideMath.ToDouble(left);
        var b = SqlWideMath.ToDouble(right);
        return name == "FDIV" ? Math.Floor(a / b) : Remainder(a, b);
    }

    /// <summary>Computes a remainder with the divisor sign.</summary>
    /// <param name="a">Dividend.</param>
    /// <param name="b">Divisor.</param>
    /// <returns>Floored remainder.</returns>
    private static double Remainder(double a, double b)
    {
        var result = a % b;
        if (result == 0)
        {
            return 0;
        }

        return (result < 0) != (b < 0) ? result + b : result;
    }
}
