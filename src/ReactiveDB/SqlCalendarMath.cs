// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Applies calendar-aware arithmetic to dates, times, timestamps and intervals.</summary>
internal static class SqlCalendarMath
{
    /// <summary>Recognizes values handled by calendar arithmetic.</summary>
    /// <param name="value">Non-null input.</param>
    /// <returns>Whether the value is temporal.</returns>
    internal static bool IsTemporal(object value) => value is DateOnly or DateTime or TimeOnly or Interval;

    /// <summary>Evaluates temporal addition or subtraction.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="operation">Arithmetic operator.</param>
    /// <returns>Temporal result.</returns>
    /// <exception cref="FormatException">The operand combination is not supported.</exception>
    internal static object Binary(object left, object right, string operation)
    {
        if (operation is not ("+" or "-"))
        {
            throw new FormatException("Unsupported temporal arithmetic operator.");
        }

        var subtract = operation == "-";
        if (left is Interval interval)
        {
            if (right is Interval other)
            {
                return Combine(interval, other, subtract);
            }

            return subtract ? throw new FormatException("Invalid temporal operands.") : Add(right, interval, false);
        }

        return right is Interval offset ? Add(left, offset, subtract) : DifferenceOrDays(left, right, subtract);
    }

    /// <summary>Combines independent interval components without normalization.</summary>
    /// <param name="left">First interval.</param>
    /// <param name="right">Second interval.</param>
    /// <param name="subtract">Subtract the second interval.</param>
    /// <returns>Combined interval.</returns>
    private static Interval Combine(Interval left, Interval right, bool subtract) => subtract
        ? new(checked(left.Months - right.Months), checked(left.Days - right.Days), checked(left.Microseconds - right.Microseconds))
        : new(checked(left.Months + right.Months), checked(left.Days + right.Days), checked(left.Microseconds + right.Microseconds));

    /// <summary>Applies an interval to a temporal value.</summary>
    /// <param name="value">Date, timestamp or clock.</param>
    /// <param name="offset">Calendar and elapsed components.</param>
    /// <param name="subtract">Subtract the offset.</param>
    /// <returns>Timestamp or time.</returns>
    /// <exception cref="FormatException">The value is not temporal.</exception>
    private static object Add(object value, Interval offset, bool subtract) => value switch
    {
        DateOnly date => Shift(date.ToDateTime(TimeOnly.MinValue), offset, subtract),
        DateTime instant => Shift(instant, offset, subtract),
        TimeOnly time => Clock(time, offset, subtract),
        _ => throw new FormatException("An interval requires a temporal operand."),
    };

    /// <summary>Applies calendar months and days before elapsed microseconds.</summary>
    /// <param name="instant">Timestamp.</param>
    /// <param name="offset">Interval.</param>
    /// <param name="subtract">Subtract the interval.</param>
    /// <returns>Shifted timestamp.</returns>
    private static DateTime Shift(DateTime instant, Interval offset, bool subtract)
    {
        var months = subtract ? checked(-offset.Months) : offset.Months;
        var days = subtract ? -(long)offset.Days : offset.Days;
        var ticks = checked(offset.Microseconds * TimeSpan.TicksPerMicrosecond);
        return instant.AddMonths(months).AddDays(days).AddTicks(subtract ? checked(-ticks) : ticks);
    }

    /// <summary>Adds elapsed clock time modulo one day.</summary>
    /// <param name="time">Clock value.</param>
    /// <param name="offset">Interval.</param>
    /// <param name="subtract">Subtract the interval.</param>
    /// <returns>Wrapped time of day.</returns>
    private static TimeOnly Clock(TimeOnly time, Interval offset, bool subtract)
    {
        var delta = (Int128)offset.Microseconds * TimeSpan.TicksPerMicrosecond;
        var ticks = ((Int128)time.Ticks + (subtract ? -delta : delta)) % TimeSpan.TicksPerDay;
        return new((long)(ticks < 0 ? ticks + TimeSpan.TicksPerDay : ticks));
    }

    /// <summary>Subtracts temporal values or shifts a date by an integer number of days.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="subtract">Whether the operator is subtraction.</param>
    /// <returns>Day count, interval or shifted date.</returns>
    /// <exception cref="FormatException">Unsupported operands.</exception>
    private static object DifferenceOrDays(object left, object right, bool subtract)
    {
        if (left is DateOnly date && IsInteger(right))
        {
            var days = Integer(right);
            return date.AddDays(subtract ? checked(-days) : days);
        }

        if (subtract && left is DateOnly first && right is DateOnly second)
        {
            return first.DayNumber - second.DayNumber;
        }

        return !subtract && right is DateOnly other && IsInteger(left) ? other.AddDays(Integer(left)) : Difference(left, right, subtract);
    }

    /// <summary>Subtracts timestamps or clock values.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="subtract">Whether the operator is subtraction.</param>
    /// <returns>Elapsed interval.</returns>
    /// <exception cref="FormatException">Unsupported operands.</exception>
    private static Interval Difference(object left, object right, bool subtract)
    {
        if (subtract && left is TimeOnly firstTime && right is TimeOnly secondTime)
        {
            return new(0, 0, (firstTime.Ticks - secondTime.Ticks) / TimeSpan.TicksPerMicrosecond);
        }

        if (subtract && ToTimestamp(left) is { } start && ToTimestamp(right) is { } end)
        {
            var ticks = start.Ticks - end.Ticks;
            return new(0, (int)(ticks / TimeSpan.TicksPerDay), (ticks % TimeSpan.TicksPerDay) / TimeSpan.TicksPerMicrosecond);
        }

        throw new FormatException("Invalid temporal operands.");
    }

    /// <summary>Recognizes integer day offsets without rounding fractional numbers.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether the operand is an integer.</returns>
    private static bool IsInteger(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or Int128;

    /// <summary>Converts an integer day offset without narrowing silently.</summary>
    /// <param name="value">Integer operand.</param>
    /// <returns>Number of days.</returns>
    private static int Integer(object value) => value is Int128 wide ? checked((int)wide) : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    /// <summary>Converts dates and timestamps to comparable timestamps.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Timestamp or null for other types.</returns>
    private static DateTime? ToTimestamp(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTime instant => instant,
        _ => null,
    };
}
