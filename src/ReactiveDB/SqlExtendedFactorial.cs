// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Computes factorials within the extended integer digit limit.</summary>
internal static class SqlExtendedFactorial
{
    /// <summary>The largest operand whose factorial has at most 100,000 decimal digits.</summary>
    private const int MaximumOperand = 25_205;

    /// <summary>The maximum number of factors multiplied directly in a tree leaf.</summary>
    private const int LeafFactorCount = 16;

    /// <summary>Computes the factorial of a bounded nonnegative integer.</summary>
    /// <param name="value">The factorial operand.</param>
    /// <returns>The factorial, with zero factorial equal to one.</returns>
    /// <exception cref="OverflowException">The operand is negative or its factorial exceeds the digit limit.</exception>
    internal static BigInteger Calculate(BigInteger value)
    {
        if (value.Sign < 0 || value > MaximumOperand)
        {
            throw new OverflowException("Factorial exceeds the extended integer digit limit.");
        }

        const int firstFactor = 2;
        if (SqlBigNumberLimit.Active is { } limit)
        {
            // The upper half of the factors alone supplies a conservative lower bound.
            var half = (int)value >> 1;
            if (half * BitOperations.Log2((uint)half) >= limit.Bits)
            {
                throw new OverflowException("Factorial exceeds the configured BIGNUM digit limit.");
            }

            return SqlBigNumber.Checked(Product(firstFactor, (int)value));
        }

        return Product(firstFactor, (int)value);
    }

    /// <summary>Multiplies an inclusive range using a balanced product tree.</summary>
    /// <param name="first">The first factor.</param>
    /// <param name="last">The last factor.</param>
    /// <returns>The range product, or one for an empty range.</returns>
    private static BigInteger Product(int first, int last)
    {
        if (last - first < LeafFactorCount)
        {
            var product = BigInteger.One;
            for (var factor = first; factor <= last; factor++)
            {
                product *= factor;
            }

            return product;
        }

        var middle = first + ((last - first) >> 1);
        return Product(first, middle) * Product(middle + 1, last);
    }
}
