// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Calculates order statistics of decimals that exceed the CLR decimal range.</summary>
internal static class SqlDecimalMiddle
{
    /// <summary>Decimal base.</summary>
    private const int Radix = 10;

    /// <summary>Number of middle positions in a sorted sample.</summary>
    private const int Pair = 2;

    /// <summary>First coefficient with too many digits.</summary>
    private static readonly BigInteger Limit = SqlExactDecimal.Power(SqlExactDecimal.MaximumPrecision);

    /// <summary>Interpolates between two decimals without binary rounding.</summary>
    /// <param name="left">Lower value.</param>
    /// <param name="right">Upper value.</param>
    /// <param name="weight">Weight of the upper value from zero to one.</param>
    /// <returns>Exact value, rounded only when it needs more than 38 digits.</returns>
    internal static object Between(object left, object right, decimal weight)
    {
        var (a, aScale) = SqlExactDecimal.Parts(left);
        var (b, bScale) = SqlExactDecimal.Parts(right);
        var (part, partScale) = SqlExactDecimal.Parts(weight);
        var scale = Math.Max(aScale, bScale);
        a *= SqlExactDecimal.Power(scale - aScale);
        b *= SqlExactDecimal.Power(scale - bScale);
        return Box((a * SqlExactDecimal.Power(partScale)) + ((b - a) * part), scale + partScale, scale);
    }

    /// <summary>Calculates the median distance from the median.</summary>
    /// <param name="values">Nonempty decimal and integer observations.</param>
    /// <returns>Exact value, rounded only when it needs more than 38 digits.</returns>
    internal static object Deviation(List<object> values)
    {
        // Twice the median and four times the deviation are integers in units of the common scale.
        const int quarter = 25;
        const int quarterScale = 2;
        var parts = values.ConvertAll(SqlExactDecimal.Parts);
        var scale = 0;
        foreach (var part in parts)
        {
            scale = Math.Max(scale, part.Scale);
        }

        var units = parts.ConvertAll(part => part.Coefficient * SqlExactDecimal.Power(scale - part.Scale));
        var center = Middle(units);
        return Box(Middle(units.ConvertAll(unit => BigInteger.Abs((unit * Pair) - center))) * quarter, scale + quarterScale, scale);
    }

    /// <summary>Adds the two middle values, which are the same one in a sample of odd size.</summary>
    /// <param name="sample">Values, sorted in place.</param>
    /// <returns>Twice the median.</returns>
    private static BigInteger Middle(List<BigInteger> sample)
    {
        sample.Sort();
        return sample[(sample.Count - 1) / Pair] + sample[sample.Count / Pair];
    }

    /// <summary>Removes zeros that a calculation added and digits that do not fit.</summary>
    /// <param name="coefficient">Calculated coefficient.</param>
    /// <param name="scale">Calculated scale.</param>
    /// <param name="minimum">Scale of the inputs.</param>
    /// <returns>Decimal value.</returns>
    private static object Box(BigInteger coefficient, int scale, int minimum)
    {
        while (scale > minimum && (coefficient % Radix).IsZero)
        {
            coefficient /= Radix;
            scale--;
        }

        var kept = scale;
        while (kept > 0 && (kept > SqlExactDecimal.MaximumPrecision || BigInteger.Abs(coefficient) >= Limit * SqlExactDecimal.Power(scale - kept)))
        {
            kept--;
        }

        return SqlExactDecimal.CheckedBox(SqlExactDecimal.Rescale(coefficient, scale, kept, MidpointRounding.ToEven), kept);
    }
}
