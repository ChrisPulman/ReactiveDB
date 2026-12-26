// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Applies calendar-aware arithmetic to dates, times, timestamps and intervals.</summary>
internal static class SqlCalendarMath
{
    /// <summary>Diagnostic for incompatible arithmetic operands.</summary>
    private const string InvalidOperands = "Invalid temporal operands.";

    /// <summary>Recognizes values handled by calendar arithmetic.</summary>
    /// <param name="value">Non-null input.</param>
    /// <returns>Whether the value is temporal.</returns>
    internal static bool IsTemporal(object value) => value is TimeOnly or SqlEndOfDay or Interval || SqlExtendedTemporal.IsCalendar(value);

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

            return subtract ? throw new FormatException(InvalidOperands) : Add(right, interval, false);
        }

        return right is Interval offset ? Add(left, offset, subtract) : DifferenceOrDays(left, right, subtract);
    }

    /// <summary>Applies calendar months and days before elapsed microseconds to an exact epoch count.</summary>
    /// <param name="nanos">Signed epoch nanoseconds.</param>
    /// <param name="offset">Interval.</param>
    /// <param name="direction">One to add or minus one to subtract.</param>
    /// <returns>Shifted epoch nanoseconds.</returns>
    internal static Int128 ShiftNanoseconds(Int128 nanos, Interval offset, int direction)
    {
        var originalDay = (long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay);
        var day = originalDay;
        if (offset.Months != 0)
        {
            var (year, month, dayOfMonth) = SqlGregorian.Fields(day);
            var totalMonths = (year * SqlGregorian.MonthsPerYear) + month - 1 + ((long)offset.Months * direction);
            year = (long)SqlExtendedTemporal.FloorDivide(totalMonths, SqlGregorian.MonthsPerYear);
            month = (int)(totalMonths - (year * SqlGregorian.MonthsPerYear)) + 1;
            day = SqlGregorian.Days(year, month, Math.Min(dayOfMonth, SqlGregorian.DaysInMonth(year, month)));
        }

        var deltaDays = day - originalDay + ((long)offset.Days * direction);
        return nanos + ((Int128)deltaDays * SqlExtendedTemporal.NanosPerDay) + ((Int128)offset.Microseconds * SqlExtendedTemporal.NanosPerMicrosecond * direction);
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
        TimeOnly time => Clock(time, offset, subtract),
        SqlEndOfDay => Clock(TimeOnly.MinValue, offset, subtract),
        _ when SqlExtendedTemporal.IsCalendar(value) => Shift(value, offset, subtract),
        _ => throw new FormatException("An interval requires a temporal operand."),
    };

    /// <summary>Applies calendar months and days before elapsed microseconds.</summary>
    /// <param name="instant">Timestamp.</param>
    /// <param name="offset">Interval.</param>
    /// <param name="subtract">Subtract the interval.</param>
    /// <returns>Shifted timestamp.</returns>
    private static object Shift(object instant, Interval offset, bool subtract)
    {
        var unit = instant switch
        {
            SqlExtendedTemporal { Unit: not SqlTemporalUnit.Date } extended => extended.Unit,
            DateTimeOffset => SqlTemporalUnit.Instant,
            NanosecondTimestamp => SqlTemporalUnit.Nanosecond,
            _ => SqlTemporalUnit.Microsecond,
        };
        if (instant is SqlExtendedTemporal { IsInfinite: true } infinity)
        {
            return new SqlExtendedTemporal(infinity.Count, unit);
        }

        var direction = subtract ? -1 : 1;
        return SqlSessionZone.For(instant) is { } zone
            ? zone.Shift(instant, offset, direction)
            : SqlExtendedTemporal.Finite(ShiftNanoseconds(SqlExtendedTemporal.EpochNanoseconds(instant), offset, direction), unit);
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
        if (IsDate(left))
        {
            return DateArithmetic(left, right, subtract);
        }

        if (!subtract && IsDate(right))
        {
            return DateArithmetic(right, left, false);
        }

        return subtract ? Difference(left, right) : throw new FormatException(InvalidOperands);
    }

    /// <summary>Applies an arithmetic operator with a date on the left.</summary>
    /// <param name="date">Date operand.</param>
    /// <param name="other">Second operand.</param>
    /// <param name="subtract">Whether to subtract.</param>
    /// <returns>Shifted date, day difference or combined timestamp.</returns>
    private static object DateArithmetic(object date, object other, bool subtract)
    {
        if (IsInteger(other))
        {
            return AddDays(date, subtract ? -(Int128)Integer(other) : Integer(other));
        }

        if (subtract && IsDate(other))
        {
            return SqlExtendedTemporal.CalendarNumber(DayNumber(date) - DayNumber(other));
        }

        return subtract ? Difference(date, other) : DateAndTime(date, other);
    }

    /// <summary>Combines one date and one clock to make an unzoned timestamp.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Combined timestamp.</returns>
    /// <exception cref="FormatException">The operands are not one date and one clock.</exception>
    private static object DateAndTime(object left, object right)
    {
        var clock = right switch
        {
            TimeOnly time => time.Ticks * SqlExtendedTemporal.NanosPerTick,
            SqlEndOfDay => SqlExtendedTemporal.NanosPerDay,
            _ => throw new FormatException(InvalidOperands),
        };
        return left is SqlExtendedTemporal { IsInfinite: true } infinity
            ? new SqlExtendedTemporal(infinity.Count, SqlTemporalUnit.Microsecond)
            : SqlExtendedTemporal.Finite(SqlExtendedTemporal.EpochNanoseconds(left) + clock, SqlTemporalUnit.Microsecond);
    }

    /// <summary>Subtracts timestamps or clock values.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Elapsed interval.</returns>
    /// <exception cref="FormatException">Unsupported operands.</exception>
    private static Interval Difference(object left, object right)
    {
        if (left is TimeOnly firstTime && right is TimeOnly secondTime)
        {
            return new(0, 0, (firstTime.Ticks - secondTime.Ticks) / TimeSpan.TicksPerMicrosecond);
        }

        if (SqlExtendedTemporal.IsCalendar(left) && SqlExtendedTemporal.IsCalendar(right)
            && SqlExtendedTemporal.Aware(left) == SqlExtendedTemporal.Aware(right))
        {
            SqlExtendedTemporal.Align(ref left, ref right);
            var nanos = SqlExtendedTemporal.EpochNanoseconds(left) - SqlExtendedTemporal.EpochNanoseconds(right);
            return new(0, checked((int)(nanos / SqlExtendedTemporal.NanosPerDay)), (long)(nanos % SqlExtendedTemporal.NanosPerDay) / SqlExtendedTemporal.NanosPerMicrosecond);
        }

        throw new FormatException(InvalidOperands);
    }

    /// <summary>Recognizes integer day offsets without rounding fractional numbers.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether the operand is an integer.</returns>
    private static bool IsInteger(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or Int128;

    /// <summary>Converts an integer day offset without narrowing silently.</summary>
    /// <param name="value">Integer operand.</param>
    /// <returns>Number of days.</returns>
    private static long Integer(object value) => value is Int128 wide ? checked((long)wide) : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    /// <summary>Recognizes both date representations.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether this is a date.</returns>
    private static bool IsDate(object value) => value is DateOnly or SqlExtendedTemporal { Unit: SqlTemporalUnit.Date };

    /// <summary>Reads the finite Unix epoch day offset.</summary>
    /// <param name="date">Date operand.</param>
    /// <returns>Signed day count.</returns>
    private static long DayNumber(object date) => (long)(SqlExtendedTemporal.EpochNanoseconds(date) / SqlExtendedTemporal.NanosPerDay);

    /// <summary>Shifts a finite date or preserves infinity.</summary>
    /// <param name="date">Date operand.</param>
    /// <param name="days">Signed delta.</param>
    /// <returns>Shifted date.</returns>
    private static object AddDays(object date, Int128 days) => date is SqlExtendedTemporal { IsInfinite: true }
        ? date
        : SqlExtendedTemporal.Date(checked((long)(DayNumber(date) + days)));
}
