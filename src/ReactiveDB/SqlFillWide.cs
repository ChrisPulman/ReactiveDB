// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact interpolation of arbitrary precision integer samples.</summary>
internal static class SqlFillWide
{
    /// <summary>Interpolates or extrapolates integer samples with exact coordinates.</summary>
    /// <param name="a">Sample at the left coordinate.</param>
    /// <param name="b">Sample at the right coordinate.</param>
    /// <param name="x">Requested coordinate.</param>
    /// <param name="left">Left anchor coordinate.</param>
    /// <param name="right">Distinct right anchor coordinate.</param>
    /// <returns>The complete signed result rounded to the nearest even integer.</returns>
    /// <exception cref="DivideByZeroException">The anchor coordinates are equal.</exception>
    internal static BigInteger Interpolate(BigInteger a, BigInteger b, decimal x, decimal left, decimal right)
    {
        var (xCoefficient, xScale) = SqlExactDecimal.Parts(x);
        var (leftCoefficient, leftScale) = SqlExactDecimal.Parts(left);
        var (rightCoefficient, rightScale) = SqlExactDecimal.Parts(right);
        var scale = Math.Max(xScale, Math.Max(leftScale, rightScale));
        xCoefficient *= SqlExactDecimal.Power(scale - xScale);
        leftCoefficient *= SqlExactDecimal.Power(scale - leftScale);
        rightCoefficient *= SqlExactDecimal.Power(scale - rightScale);
        var denominator = rightCoefficient - leftCoefficient;
        var numerator = (a * denominator) + ((b - a) * (xCoefficient - leftCoefficient));
        return SqlExactDecimal.Divide(numerator, denominator, MidpointRounding.ToEven);
    }
}
