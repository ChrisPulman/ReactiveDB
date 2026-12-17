// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Computes floating point histogram boundaries.</summary>
internal static class SqlEquiDouble
{
    /// <summary>Two-unit multiplier.</summary>
    private const int Two = 2;

    /// <summary>Decimal base.</summary>
    private const double Ten = 10;

    /// <summary>Five-unit divisor.</summary>
    private const double Five = 5;

    /// <summary>Threshold for the larger two divisor.</summary>
    private const double Three = 3;

    /// <summary>Creates ascending floating point boundaries.</summary>
    /// <param name="min">Minimum.</param>
    /// <param name="inputMax">Maximum.</param>
    /// <param name="count">Requested count.</param>
    /// <param name="nice">Nice rounding.</param>
    /// <returns>Boundaries.</returns>
    /// <exception cref="FormatException">Invalid bounds.</exception>
    internal static ReadOnlyCollection<object?> Create(double min, double inputMax, int count, bool nice)
    {
        if (!double.IsFinite(min) || !double.IsFinite(inputMax) || min > inputMax)
        {
            throw new FormatException("Invalid histogram bounds.");
        }

        if (min.CompareTo(inputMax) is 0)
        {
            return Array.AsReadOnly<object?>([inputMax]);
        }

        var span = inputMax - min;
        var step = double.IsFinite(span) ? span / count : (inputMax / count) - (min / count);
        var power = Power(step);
        var max = inputMax;
        if (nice)
        {
            step = Nice(step, power);
            max = Round(inputMax, step, true);
            count *= Two;
        }

        var multiplier = Ten / power;
        return max - step >= max || (nice && !double.IsFinite(multiplier)) ? Array.AsReadOnly<object?>([max]) : Boundaries(min, Math.Max(max, inputMax), step, multiplier, count, nice);
    }

    /// <summary>Interpolates downward to preserve floating point boundary behavior.</summary>
    /// <param name="min">Minimum.</param>
    /// <param name="max">Maximum.</param>
    /// <param name="step">Step.</param>
    /// <param name="multiplier">Decimal rounding scale.</param>
    /// <param name="count">Maximum count.</param>
    /// <param name="nice">Nice rounding.</param>
    /// <returns>Boundaries.</returns>
    private static ReadOnlyCollection<object?> Boundaries(double min, double max, double step, double multiplier, int count, bool nice)
    {
        var result = new List<object?>();
        for (var boundary = max; boundary > min; boundary -= step)
        {
            var value = nice ? Math.Round(boundary * multiplier, MidpointRounding.AwayFromZero) / multiplier : boundary;
            if (result.Count > 0 && ((double)result[^1]!).CompareTo(value) is 0)
            {
                continue;
            }

            if (value <= min || result.Count >= count)
            {
                break;
            }

            result.Add(value);
        }

        result[0] = Math.Max((double)result[0]!, max);
        result.Reverse();
        return result.AsReadOnly();
    }

    /// <summary>Finds the power of ten below a positive step.</summary>
    /// <param name="step">Step.</param>
    /// <returns>Power of ten.</returns>
    private static double Power(double step)
    {
        double power = 1;
        if (step < 1)
        {
            while (power > step)
            {
                power /= Ten;
            }

            return power;
        }

        while (power < step)
        {
            power *= Ten;
        }

        return power / Ten;
    }

    /// <summary>Selects the nearest preferred decimal step.</summary>
    /// <param name="step">Step.</param>
    /// <param name="power">Decimal scale.</param>
    /// <returns>Rounded step.</returns>
    private static double Nice(double step, double power)
    {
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
        return Math.Abs(step - a) < Math.Abs(step - b) ? a : b;
    }

    /// <summary>Rounds to a divisor, retaining finite inputs on overflow.</summary>
    /// <param name="value">Value.</param>
    /// <param name="divisor">Divisor.</param>
    /// <param name="ceiling">Whether rounding upward.</param>
    /// <returns>Rounded value.</returns>
    private static double Round(double value, double divisor, bool ceiling)
    {
        var result = (ceiling ? Math.Ceiling(value / divisor) : Math.Round(value / divisor, MidpointRounding.AwayFromZero)) * divisor;
        return double.IsFinite(result) ? result : value;
    }
}
