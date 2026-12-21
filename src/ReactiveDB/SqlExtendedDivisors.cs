// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact greatest common divisor and least common multiple calculations for extended integers.</summary>
internal static class SqlExtendedDivisors
{
    /// <summary>Calculates a nonnegative divisor or multiple with exact operand validation.</summary>
    /// <param name="left">First integer operand.</param>
    /// <param name="right">Second integer operand.</param>
    /// <param name="lcm">Whether to calculate the least common multiple.</param>
    /// <returns>A nonnegative result within the extended integer digit limit.</returns>
    /// <exception cref="OverflowException">The result exceeds the applicable integer limit.</exception>
    internal static BigInteger Calculate(object left, object right, bool lcm)
    {
        var first = BigInteger.Abs(SqlBigNumber.RequireInteger(left));
        var second = BigInteger.Abs(SqlBigNumber.RequireInteger(right));
        var divisor = BigInteger.GreatestCommonDivisor(first, second);
        var result = lcm ? LeastCommonMultiple(first, second, divisor) : divisor;
        return SqlBigNumber.Checked(result);
    }

    /// <summary>Calculates the least common multiple without multiplying before division.</summary>
    /// <param name="first">First nonnegative integer.</param>
    /// <param name="second">Second nonnegative integer.</param>
    /// <param name="divisor">Greatest common divisor of the operands.</param>
    /// <returns>Zero if either operand is zero, otherwise their least common multiple.</returns>
    private static BigInteger LeastCommonMultiple(BigInteger first, BigInteger second, BigInteger divisor) =>
        first.IsZero || second.IsZero ? BigInteger.Zero : (first / divisor) * second;
}
