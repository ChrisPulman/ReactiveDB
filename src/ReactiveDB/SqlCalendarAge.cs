// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes symbolic calendar ages without treating months as elapsed days.</summary>
internal static class SqlCalendarAge
{
    /// <summary>Subtracts the second date or timestamp from the first.</summary>
    /// <param name="left">Later or earlier value.</param>
    /// <param name="right">Reference value.</param>
    /// <returns>Signed calendar age.</returns>
    internal static object? Calculate(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        var a = Date(left);
        var b = Date(right);
        var sign = a < b ? -1 : 1;
        if (sign < 0)
        {
            (a, b) = (b, a);
        }

        const int monthsPerYear = 12;
        var months = ((a.Year - b.Year) * monthsPerYear) + a.Month - b.Month;
        var days = a.Day - b.Day;
        var micros = ((TimeOnly.FromDateTime(a).Ticks / TimeSpan.TicksPerMicrosecond) - (TimeOnly.FromDateTime(b).Ticks / TimeSpan.TicksPerMicrosecond));
        const long microsPerDay = TimeSpan.TicksPerDay / TimeSpan.TicksPerMicrosecond;
        if (micros < 0)
        {
            micros += microsPerDay;
            days--;
        }

        var borrowedDays = DateTime.DaysInMonth(b.Year, b.Month);
        while (days < 0)
        {
            days += borrowedDays;
            months--;
        }

        return new Interval(months * sign, days * sign, micros * sign);
    }

    /// <summary>Promotes date inputs and rejects noncalendar operands.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Timestamp.</returns>
    /// <exception cref="FormatException">Wrong operand kind.</exception>
    private static DateTime Date(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTime timestamp => timestamp,
        _ => throw new FormatException("AGE requires dates or timestamps."),
    };
}
