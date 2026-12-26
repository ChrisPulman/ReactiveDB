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
    /// <exception cref="FormatException">The operands have no calendar age.</exception>
    internal static object? Calculate(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        Validate(left, right);
        var a = SqlDateDifference.Nanoseconds(SqlSessionZone.Civil(left), false);
        var b = SqlDateDifference.Nanoseconds(SqlSessionZone.Civil(right), false);
        var sign = a < b ? -1 : 1;
        if (sign < 0)
        {
            (a, b) = (b, a);
        }

        var later = Split(a);
        var earlier = Split(b);
        var months = ((later.Year - earlier.Year) * SqlGregorian.MonthsPerYear) + later.Month - earlier.Month;
        var days = later.Day - earlier.Day;
        var micros = (later.Clock - earlier.Clock) / SqlExtendedTemporal.NanosPerMicrosecond;
        const long microsPerDay = SqlExtendedTemporal.NanosPerDay / SqlExtendedTemporal.NanosPerMicrosecond;
        if (micros < 0)
        {
            micros += microsPerDay;
            days--;
        }

        var borrowedDays = SqlGregorian.DaysInMonth(earlier.Year, earlier.Month);
        while (days < 0)
        {
            days += borrowedDays;
            months--;
        }

        return new Interval(checked((int)(months * sign)), days * sign, micros * sign);
    }

    /// <summary>Rejects infinite, clock and mixed-timeline operands.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <exception cref="FormatException">The operands have no calendar age.</exception>
    private static void Validate(object left, object right)
    {
        if (left is SqlExtendedTemporal { IsInfinite: true } || right is SqlExtendedTemporal { IsInfinite: true })
        {
            throw new FormatException("AGE is undefined for infinite operands.");
        }

        if (left is TimeOnly || right is TimeOnly || SqlExtendedTemporal.Aware(left) != SqlExtendedTemporal.Aware(right))
        {
            throw new FormatException("AGE requires dates or timestamps.");
        }
    }

    /// <summary>Splits an exact epoch count into Gregorian fields and its clock.</summary>
    /// <param name="nanos">Signed epoch nanoseconds.</param>
    /// <returns>Astronomical year, month, day and nanoseconds since midnight.</returns>
    private static (long Year, int Month, int Day, long Clock) Split(Int128 nanos)
    {
        var days = (long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay);
        var (year, month, day) = SqlGregorian.Fields(days);
        return (year, month, day, (long)(nanos - ((Int128)days * SqlExtendedTemporal.NanosPerDay)));
    }
}
