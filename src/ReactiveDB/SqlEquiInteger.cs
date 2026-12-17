// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Computes integer histogram boundaries with wide intermediates.</summary>
internal static class SqlEquiInteger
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
    internal static ReadOnlyCollection<object?> Create(long minimum, long maximum, int count, bool nice)
    {
        if (minimum > maximum)
        {
            throw new FormatException("Histogram maximum is smaller than minimum.");
        }

        if (minimum == maximum)
        {
            return Array.AsReadOnly<object?>([maximum]);
        }

        var min = (Int128)minimum * Factor;
        var max = (Int128)maximum * Factor;
        var step = Int128.Max((max - min) / count, 1);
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
    private static ReadOnlyCollection<object?> Boundaries(long minimum, long maximum, Int128 min, Int128 max, Int128 step, int count)
    {
        var result = new List<object?>();
        for (var boundary = max; boundary > min; boundary -= step)
        {
            var value = (long)Int128.Clamp(boundary / Factor, long.MinValue, long.MaxValue);
            if (result.Count > 0)
            {
                if (value < minimum || result.Count >= count)
                {
                    break;
                }

                if ((long)result[^1]! == value)
                {
                    continue;
                }
            }

            result.Add(value);
        }

        result[0] = Math.Max((long)result[0]!, maximum);
        result.Reverse();
        return result.AsReadOnly();
    }

    /// <summary>Chooses the nearest decimal divisor.</summary>
    /// <param name="step">Input step.</param>
    /// <returns>Rounded step.</returns>
    private static Int128 Nice(Int128 step)
    {
        Int128 power = 1;
        while (power < step)
        {
            power *= Ten;
        }

        power /= Ten;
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
        return Int128.Abs(step - a) < Int128.Abs(step - b) ? a : b;
    }

    /// <summary>Rounds a scaled integer to a divisor.</summary>
    /// <param name="value">Value.</param>
    /// <param name="divisor">Divisor.</param>
    /// <param name="ceiling">Whether rounding upward.</param>
    /// <returns>Rounded value.</returns>
    private static Int128 Round(Int128 value, Int128 divisor, bool ceiling) =>
        divisor == 0 ? value : (value + (ceiling ? divisor - 1 : divisor / Two)) / divisor * divisor;
}
