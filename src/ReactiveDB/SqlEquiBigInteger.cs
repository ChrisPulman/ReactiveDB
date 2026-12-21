// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Computes integer histogram boundaries with wide intermediates.</summary>
internal static class SqlEquiBigInteger
{
    /// <summary>Fractional precision for integer interpolation.</summary>
    private const int Factor = 1_000;

    /// <summary>Two-unit multiplier.</summary>
    private const int Two = 2;

    /// <summary>Decimal base.</summary>
    private const int Ten = 10;

    /// <summary>Five-unit divisor.</summary>
    private const int Five = 5;

    /// <summary>Threshold for the larger two divisor.</summary>
    private const int Three = 3;

    /// <summary>Creates ascending integer boundaries.</summary>
    /// <param name="minimum">Minimum.</param>
    /// <param name="maximum">Maximum.</param>
    /// <param name="count">Count.</param>
    /// <param name="nice">Nice rounding.</param>
    /// <returns>Boundaries.</returns>
    /// <exception cref="FormatException">Reversed bounds.</exception>
    internal static ReadOnlyCollection<object?> Create(BigInteger minimum, BigInteger maximum, int count, bool nice)
    {
        if (minimum > maximum)
        {
            throw new FormatException("Histogram maximum is smaller than minimum.");
        }

        if (minimum == maximum)
        {
            return Array.AsReadOnly<object?>([maximum]);
        }

        var min = minimum * Factor;
        var max = maximum * Factor;
        var step = BigInteger.Max((max - min) / count, 1);
        if (nice)
        {
            var roundedStep = Nice(step);
            var roundedMax = Round(max, roundedStep, true);
            if (roundedMax != min && roundedStep != 0)
            {
                max = roundedMax;
                step = roundedStep;
            }

            count *= Two;
        }

        return Boundaries(minimum, maximum, min, max, step, count);
    }

    /// <summary>Interpolates and removes duplicate truncated boundaries.</summary>
    /// <param name="minimum">Original minimum.</param>
    /// <param name="maximum">Original maximum.</param>
    /// <param name="min">Scaled minimum.</param>
    /// <param name="max">Scaled maximum.</param>
    /// <param name="step">Scaled step.</param>
    /// <param name="count">Maximum result count.</param>
    /// <returns>Boundaries.</returns>
    private static ReadOnlyCollection<object?> Boundaries(BigInteger minimum, BigInteger maximum, BigInteger min, BigInteger max, BigInteger step, int count)
    {
        var result = new List<object?>();
        for (var boundary = max; boundary > min; boundary -= step)
        {
            var value = SqlBigNumber.Checked(boundary / Factor);
            if (result.Count > 0)
            {
                if (value < minimum || result.Count >= count)
                {
                    break;
                }

                if ((BigInteger)result[^1]! == value)
                {
                    continue;
                }
            }

            result.Add(value);
        }

        result[0] = BigInteger.Max((BigInteger)result[0]!, maximum);
        result.Reverse();
        return result.AsReadOnly();
    }

    /// <summary>Chooses the nearest decimal divisor.</summary>
    /// <param name="step">Input step.</param>
    /// <returns>Rounded step.</returns>
    private static BigInteger Nice(BigInteger step)
    {
        // The lower bound 2^(bits - 1) places the exact decimal scale within one power of ten.
        const double logTwo = 0.3010299956639812;
        var power = SqlExactDecimal.Power((int)((step.GetBitLength() - 1) * logTwo));
        if (power >= step)
        {
            power /= Ten;
        }
        else if (power * Ten < step)
        {
            power *= Ten;
        }

        var two = power * Two;
        var five = power;
        if (power * Three <= step)
        {
            two *= Five;
        }

        if (power * Two <= step)
        {
            five *= Five;
        }

        var a = Round(step, two, false);
        var b = Round(step, five, false);
        return BigInteger.Abs(step - a) < BigInteger.Abs(step - b) ? a : b;
    }

    /// <summary>Rounds a scaled integer to a divisor.</summary>
    /// <param name="value">Value.</param>
    /// <param name="divisor">Divisor.</param>
    /// <param name="ceiling">Whether rounding upward.</param>
    /// <returns>Rounded value.</returns>
    private static BigInteger Round(BigInteger value, BigInteger divisor, bool ceiling) =>
        divisor == 0 ? value : (value + (ceiling ? divisor - 1 : divisor / Two)) / divisor * divisor;
}
