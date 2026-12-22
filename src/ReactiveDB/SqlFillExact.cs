// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Interpolates exact decimal coefficients without narrowing their precision.</summary>
internal static class SqlFillExact
{
    /// <summary>Interpolates at a shared scale, rounding coefficient ties to even.</summary>
    /// <param name="a">The left sample.</param>
    /// <param name="b">The right sample.</param>
    /// <param name="x">The requested coordinate.</param>
    /// <param name="left">The left coordinate.</param>
    /// <param name="right">The right coordinate.</param>
    /// <returns>The interpolated exact value at the maximum sample scale.</returns>
    internal static ExactDecimal Interpolate(object a, object b, decimal x, decimal left, decimal right)
    {
        var lower = SqlExactDecimal.Parts(a);
        var upper = SqlExactDecimal.Parts(b);
        var scale = Math.Max(lower.Scale, upper.Scale);
        var first = lower.Coefficient * SqlExactDecimal.Power(scale - lower.Scale);
        var last = upper.Coefficient * SqlExactDecimal.Power(scale - upper.Scale);
        var coefficient = SqlFillWide.Interpolate(first, last, x, left, right);
        return new((Int128)coefficient, scale);
    }

    /// <summary>Handles decimal spans that overflow before the final value is known.</summary>
    /// <param name="a">Left sample.</param>
    /// <param name="b">Right sample.</param>
    /// <param name="x">Requested coordinate.</param>
    /// <param name="left">Lower coordinate.</param>
    /// <param name="right">Upper coordinate.</param>
    /// <returns>The result at the finest representable decimal scale.</returns>
    /// <exception cref="OverflowException">The final value exceeds the decimal range.</exception>
    internal static decimal Recover(decimal a, decimal b, decimal x, decimal left, decimal right)
    {
        var lower = SqlExactDecimal.Parts(a);
        var upper = SqlExactDecimal.Parts(b);
        var first = lower.Coefficient * SqlExactDecimal.Power(SqlExactDecimal.ClrScale - lower.Scale);
        var last = upper.Coefficient * SqlExactDecimal.Power(SqlExactDecimal.ClrScale - upper.Scale);
        var coefficient = SqlFillWide.Interpolate(first, last, x, left, right);
        for (var scale = SqlExactDecimal.ClrScale; scale >= 0; scale--)
        {
            var scaled = SqlExactDecimal.Rescale(coefficient, SqlExactDecimal.ClrScale, scale, MidpointRounding.ToEven);
            if (SqlExactDecimal.Box(scaled, scale) is decimal result)
            {
                return result;
            }
        }

        throw new OverflowException("FILL result exceeds the decimal range.");
    }
}
