// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Exact signed 128-bit binomial coefficients.</summary>
internal static class SqlBinomial
{
    /// <summary>Computes a coefficient with cancellation before multiplication.</summary>
    /// <param name="left">Population.</param>
    /// <param name="right">Selection.</param>
    /// <returns>The coefficient, or null.</returns>
    /// <exception cref="OverflowException">Negative inputs or an unrepresentable result.</exception>
    /// <exception cref="FormatException">Nonintegral input.</exception>
    internal static object? Calculate(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        var n = Integer(left);
        var k = Integer(right);
        if (n < 0 || k < 0)
        {
            throw new OverflowException("Binomial arguments must be nonnegative.");
        }

        if (k > n)
        {
            return (Int128)0;
        }

        k = Int128.Min(k, n - k);
        Int128 result = 1;
        for (Int128 i = 1; i <= k; i++)
        {
            var numerator = n - k + i;
            var divisor = Gcd(numerator, i);
            numerator /= divisor;
            result = checked((result / (i / divisor)) * numerator);
        }

        return result;
    }

    /// <summary>Finds the greatest common divisor of positive operands.</summary>
    /// <param name="a">First operand.</param>
    /// <param name="b">Second operand.</param>
    /// <returns>The divisor.</returns>
    private static Int128 Gcd(Int128 a, Int128 b)
    {
        while (b != 0)
        {
            var remainder = a % b;
            a = b;
            b = remainder;
        }

        return a;
    }

    /// <summary>Converts an exact integral operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Integral value.</returns>
    /// <exception cref="FormatException">Fractional operand.</exception>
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
