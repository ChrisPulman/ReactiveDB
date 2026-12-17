// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses explicit calendar and elapsed interval units.</summary>
internal static class SqlInterval
{
    /// <summary>Microseconds in a second.</summary>
    private const long Second = 1_000_000;

    /// <summary>Months in one year.</summary>
    private const int MonthsPerYear = 12;

    /// <summary>Days in one week.</summary>
    private const int DaysPerWeek = 7;

    /// <summary>Days in a comparison month.</summary>
    private const int DaysPerMonth = 30;

    /// <summary>Attempts invariant conversion to an interval.</summary>
    /// <param name="value">Input interval or text.</param>
    /// <returns>Interval or null for invalid input.</returns>
    internal static object? Convert(object value)
    {
        if (value is Interval)
        {
            return value;
        }

        if (value is not string text)
        {
            return null;
        }

        try
        {
            return Parse(text);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Reads independent signed unit pairs.</summary>
    /// <param name="text">Interval text.</param>
    /// <returns>Calendar interval.</returns>
    /// <exception cref="FormatException">Invalid units or quantities.</exception>
    private static Interval Parse(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            throw new FormatException("Expected interval units.");
        }

        var months = 0;
        var days = 0;
        var micros = 0L;
        for (var i = 0; i < words.Length; i++)
        {
            var number = words[i];
            if (number.Contains(':', StringComparison.Ordinal))
            {
                micros = checked(micros + Clock(number));
                continue;
            }

            i++;
            if (i == words.Length)
            {
                throw new FormatException("Expected an interval unit.");
            }

            var quantity = decimal.Parse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            var unit = Unit(words[i]);
            switch (unit)
            {
                case "YEAR":
                {
                    months = checked(months + (int)(quantity * MonthsPerYear));
                    break;
                }

                case "MONTH":
                {
                    months = checked(months + (int)quantity);
                    var remainingDays = (quantity - decimal.Truncate(quantity)) * DaysPerMonth;
                    days = checked(days + (int)remainingDays);
                    micros = checked(micros + (long)((remainingDays - decimal.Truncate(remainingDays)) * TimeSpan.MicrosecondsPerDay));
                    break;
                }

                case "WEEK":
                {
                    days = checked(days + (int)(quantity * DaysPerWeek));
                    break;
                }

                case "DAY":
                {
                    days = checked(days + (int)quantity);
                    micros = checked(micros + (long)((quantity - decimal.Truncate(quantity)) * TimeSpan.MicrosecondsPerDay));
                    break;
                }

                default:
                {
                    micros = checked(micros + (long)(quantity * Scale(unit)));
                    break;
                }
            }
        }

        return new(months, days, micros);
    }

    /// <summary>Removes one valid plural suffix.</summary>
    /// <param name="text">Unit spelling.</param>
    /// <returns>Singular uppercase unit.</returns>
    private static string Unit(string text)
    {
        var unit = text.ToUpperInvariant();
        return unit.EndsWith("SS", StringComparison.Ordinal) ? unit : unit.TrimEnd('S');
    }

    /// <summary>Resolves elapsed units.</summary>
    /// <param name="unit">Singular uppercase unit.</param>
    /// <returns>Microseconds per unit.</returns>
    /// <exception cref="FormatException">Unknown unit.</exception>
    private static long Scale(string unit) => unit switch
    {
        "HOUR" => Second * TimeSpan.SecondsPerHour,
        "MINUTE" => Second * TimeSpan.SecondsPerMinute,
        "SECOND" => Second,
        "MILLISECOND" => TimeSpan.MicrosecondsPerMillisecond,
        "MICROSECOND" => 1,
        _ => throw new FormatException("Unknown interval unit."),
    };

    /// <summary>Reads an extended signed hour clock.</summary>
    /// <param name="text">Hours, minutes and seconds.</param>
    /// <returns>Elapsed microseconds.</returns>
    /// <exception cref="FormatException">Invalid clock.</exception>
    private static long Clock(string text)
    {
        var negative = text.StartsWith('-');
        var unsigned = text.StartsWith('-') || text.StartsWith('+') ? text[1..] : text;
        if (unsigned.AsSpan().ContainsAny('+', '-'))
        {
            throw new FormatException("Invalid interval clock sign.");
        }

        var parts = unsigned.Split(':');
        const int count = 3;
        if (parts.Length != count)
        {
            throw new FormatException("Expected hours, minutes and seconds.");
        }

        var hours = decimal.Parse(parts[0], CultureInfo.InvariantCulture);
        var minutes = decimal.Parse(parts[1], CultureInfo.InvariantCulture);
        var seconds = decimal.Parse(parts[2], CultureInfo.InvariantCulture);
        const int radix = 60;
        if (minutes >= radix || seconds >= radix || hours != decimal.Truncate(hours) || minutes != decimal.Truncate(minutes))
        {
            throw new FormatException("Invalid interval clock.");
        }

        var result = checked((long)(((((hours * radix) + minutes) * radix) + seconds) * Second));
        return negative ? checked(-result) : result;
    }
}
