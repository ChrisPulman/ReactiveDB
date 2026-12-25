// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Formats PostgreSQL times outside the range of the CLR types as the server does.</summary>
internal static class PostgreSqlTime
{
    /// <summary>Text of a time after every other time.</summary>
    private const string Infinity = "infinity";

    /// <summary>Text of a time before every other time.</summary>
    private const string NegativeInfinity = "-infinity";

    /// <summary>Days after which the calendar repeats.</summary>
    private const int CycleDays = 146_097;

    /// <summary>Years after which the calendar repeats.</summary>
    private const int CycleYears = 400;

    /// <summary>Months in a year.</summary>
    private const int YearMonths = 12;

    /// <summary>First day of the PostgreSQL calendar.</summary>
    private static readonly DateOnly Epoch = new(2000, 1, 1);

    /// <summary>Microseconds of the first time that .NET can hold.</summary>
    private static readonly long Minimum = (DateTime.MinValue - Epoch.ToDateTime(TimeOnly.MinValue)).Ticks / TimeSpan.TicksPerMicrosecond;

    /// <summary>Microseconds of the last time that .NET can hold.</summary>
    private static readonly long Maximum = (DateTime.MaxValue - Epoch.ToDateTime(TimeOnly.MinValue)).Ticks / TimeSpan.TicksPerMicrosecond;

    /// <summary>Reports whether .NET can hold a time.</summary>
    /// <param name="microseconds">Microseconds since the start of 2000.</param>
    /// <returns>Whether the provider converts it without an error.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsOrdinary(long microseconds) => microseconds >= Minimum && microseconds <= Maximum;

    /// <summary>Formats a date.</summary>
    /// <param name="days">Days since the first day of 2000.</param>
    /// <returns>The date, with a suffix before the first year.</returns>
    internal static string Date(int days) => days switch
    {
        int.MaxValue => Infinity,
        int.MinValue => NegativeInfinity,
        _ => Join(days, string.Empty),
    };

    /// <summary>Formats a date and time.</summary>
    /// <param name="microseconds">Microseconds since the start of 2000.</param>
    /// <param name="offset">Offset written after the time.</param>
    /// <returns>The date and time.</returns>
    internal static string Timestamp(long microseconds, string offset)
    {
        if (microseconds is long.MaxValue or long.MinValue)
        {
            return microseconds > 0 ? Infinity : NegativeInfinity;
        }

        var (days, rest) = Math.DivRem(microseconds, TimeSpan.MicrosecondsPerDay);
        if (rest < 0)
        {
            days--;
            rest += TimeSpan.MicrosecondsPerDay;
        }

        return Join(days, $" {Clock(rest)}{offset}");
    }

    /// <summary>Formats a time of day or a duration.</summary>
    /// <param name="microseconds">Microseconds, which can exceed one day.</param>
    /// <returns>Hours, minutes, seconds and any fraction.</returns>
    internal static string Clock(long microseconds)
    {
        var sign = microseconds < 0 ? "-" : string.Empty;
        var (hours, rest) = Math.DivRem(Math.Abs(microseconds), TimeSpan.MicrosecondsPerHour);
        var clock = TimeSpan.FromMicroseconds(rest).ToString(@"mm\:ss\.FFFFFF", CultureInfo.InvariantCulture).TrimEnd('.');
        return $"{sign}{hours.ToString("00", CultureInfo.InvariantCulture)}:{clock}";
    }

    /// <summary>Formats an interval, whose months and days have no fixed length.</summary>
    /// <param name="months">Months.</param>
    /// <param name="days">Days.</param>
    /// <param name="microseconds">Time.</param>
    /// <returns>The parts that are not zero.</returns>
    internal static string Interval(int months, int days, long microseconds)
    {
        var text = new StringBuilder();
        var isNegative = Append(text, false, months / YearMonths, "year");
        isNegative = Append(text, isNegative, months % YearMonths, "mon");
        isNegative = Append(text, isNegative, days, "day");
        if (microseconds != 0 || text.Length == 0)
        {
            _ = text.Append(isNegative && microseconds > 0 ? "+" : string.Empty).Append(Clock(microseconds));
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>Appends one part of an interval. A positive part after a negative one has a sign, as the server writes it.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="isNegative">Whether the part before was negative.</param>
    /// <param name="count">Number of units.</param>
    /// <param name="unit">Singular unit.</param>
    /// <returns>Whether the last written part was negative.</returns>
    private static bool Append(StringBuilder text, bool isNegative, int count, string unit)
    {
        if (count == 0)
        {
            return isNegative;
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"{(isNegative && count > 0 ? "+" : string.Empty)}{count} {unit}{(count == 1 ? string.Empty : "s")} ");
        return count < 0;
    }

    /// <summary>Formats a date in a calendar that is extended in both directions.</summary>
    /// <param name="days">Days since the first day of 2000.</param>
    /// <param name="time">Text between the date and the era.</param>
    /// <returns>The complete text.</returns>
    private static string Join(long days, string time)
    {
        var (cycles, rest) = Math.DivRem(days, CycleDays);
        if (rest < 0)
        {
            cycles--;
            rest += CycleDays;
        }

        var date = Epoch.AddDays((int)rest);
        var year = date.Year + (cycles * CycleYears);
        var (shown, era) = year > 0 ? (year, string.Empty) : (1 - year, " BC");
        return $"{shown.ToString("0000", CultureInfo.InvariantCulture)}{date.ToString("-MM-dd", CultureInfo.InvariantCulture)}{time}{era}";
    }
}
