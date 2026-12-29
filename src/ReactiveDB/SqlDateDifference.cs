// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Computes calendar boundaries and complete elapsed units.</summary>
internal static class SqlDateDifference
{
    /// <summary>Units accepted for date differences.</summary>
    private static readonly FrozenDictionary<string, Unit> Units = new Dictionary<string, Unit>(StringComparer.OrdinalIgnoreCase)
    {
        ["millennium"] = Unit.Millennium, ["millenniums"] = Unit.Millennium, ["millennia"] = Unit.Millennium, ["millenium"] = Unit.Millennium, ["mil"] = Unit.Millennium, ["mils"] = Unit.Millennium,
        ["century"] = Unit.Century, ["centuries"] = Unit.Century, ["cent"] = Unit.Century, ["c"] = Unit.Century,
        ["decade"] = Unit.Decade, ["decades"] = Unit.Decade, ["dec"] = Unit.Decade, ["decs"] = Unit.Decade,
        ["year"] = Unit.Year, ["years"] = Unit.Year, ["yr"] = Unit.Year, ["yrs"] = Unit.Year, ["y"] = Unit.Year,
        ["quarter"] = Unit.Quarter, ["quarters"] = Unit.Quarter,
        ["month"] = Unit.Month, ["months"] = Unit.Month, ["mon"] = Unit.Month, ["mons"] = Unit.Month,
        ["week"] = Unit.Week, ["weeks"] = Unit.Week, ["w"] = Unit.Week, ["yearweek"] = Unit.Week,
        ["day"] = Unit.Day, ["days"] = Unit.Day, ["d"] = Unit.Day, ["dayofmonth"] = Unit.Day,
        ["dayofweek"] = Unit.Day, ["dow"] = Unit.Day, ["weekday"] = Unit.Day, ["isodow"] = Unit.Day, ["doy"] = Unit.Day, ["dayofyear"] = Unit.Day,
        ["julian"] = Unit.Day, ["jd"] = Unit.Day,
        ["weekofyear"] = Unit.Week, ["isoyear"] = Unit.IsoYear,
        ["hour"] = Unit.Hour, ["hours"] = Unit.Hour, ["hr"] = Unit.Hour, ["hrs"] = Unit.Hour, ["h"] = Unit.Hour,
        ["minute"] = Unit.Minute, ["minutes"] = Unit.Minute, ["min"] = Unit.Minute, ["mins"] = Unit.Minute, ["m"] = Unit.Minute,
        ["second"] = Unit.Second, ["seconds"] = Unit.Second, ["sec"] = Unit.Second, ["secs"] = Unit.Second, ["s"] = Unit.Second, ["epoch"] = Unit.Second,
        ["millisecond"] = Unit.Millisecond, ["milliseconds"] = Unit.Millisecond, ["ms"] = Unit.Millisecond, ["msec"] = Unit.Millisecond,
        ["msecs"] = Unit.Millisecond, ["msecond"] = Unit.Millisecond, ["mseconds"] = Unit.Millisecond,
        ["microsecond"] = Unit.Microsecond, ["microseconds"] = Unit.Microsecond, ["us"] = Unit.Microsecond, ["usec"] = Unit.Microsecond,
        ["usecs"] = Unit.Microsecond, ["usecond"] = Unit.Microsecond, ["useconds"] = Unit.Microsecond,
        ["nanosecond"] = Unit.Nanosecond, ["nanoseconds"] = Unit.Nanosecond, ["ns"] = Unit.Nanosecond, ["nsec"] = Unit.Nanosecond,
        ["nsecs"] = Unit.Nanosecond, ["nsecond"] = Unit.Nanosecond, ["nseconds"] = Unit.Nanosecond,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Supported parts.</summary>
    private enum Unit
    {
        /// <summary>ISO week-numbering year.</summary>
        IsoYear = -1,
        /// <summary>Calendar millennium.</summary>
        Millennium = 0,
        /// <summary>Calendar century.</summary>
        Century = 1,
        /// <summary>Calendar decade.</summary>
        Decade = 2,
        /// <summary>Calendar year.</summary>
        Year = 3,
        /// <summary>Calendar quarter.</summary>
        Quarter = 4,
        /// <summary>Calendar month.</summary>
        Month = 5,
        /// <summary>Seven days.</summary>
        Week = 6,
        /// <summary>Calendar day.</summary>
        Day = 7,
        /// <summary>Clock hour.</summary>
        Hour = 8,
        /// <summary>Clock minute.</summary>
        Minute = 9,
        /// <summary>Clock second.</summary>
        Second = 10,
        /// <summary>One millisecond.</summary>
        Millisecond = 11,
        /// <summary>One microsecond.</summary>
        Microsecond = 12,
        /// <summary>One nanosecond.</summary>
        Nanosecond = 13,
    }

    /// <summary>Recognizes the supported functions.</summary>
    /// <param name="name">Uppercase name.</param>
    /// <returns>Whether the function is supported.</returns>
    internal static bool Supports(string name) => name is "AGE" or "DATE_DIFF" or "DATEDIFF" or "DATE_SUB" or "DATESUB";

    /// <summary>Binds three arguments once.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Result selector.</returns>
    /// <exception cref="FormatException">Wrong arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "AGE")
        {
            const int pair = 2;
            if (args.Count != pair)
            {
                throw new FormatException("AGE requires two arguments.");
            }

            return row => SqlCalendarAge.Calculate(args[0](row), args[1](row));
        }

        const int arity = 3;
        if (args.Count != arity)
        {
            throw new FormatException("Date difference requires three arguments.");
        }

        var complete = name is "DATE_SUB" or "DATESUB";
        return row => args[0](row) is { } part && args[1](row) is { } start && args[2](row) is { } end
            ? Evaluate(SqlMath.Text(part)!, start, end, complete)
            : null;
    }

    /// <summary>Promotes a date, time or timestamp to exact epoch nanoseconds.</summary>
    /// <param name="value">Finite temporal value.</param>
    /// <param name="exact">Keep nanoseconds instead of truncating to microseconds.</param>
    /// <returns>Signed nanoseconds; clocks count from midnight.</returns>
    /// <exception cref="FormatException">Non-temporal input.</exception>
    internal static Int128 Nanoseconds(object value, bool exact)
    {
        var nanos = value switch
        {
            TimeOnly time => (Int128)time.Ticks * SqlExtendedTemporal.NanosPerTick,
            _ when SqlExtendedTemporal.IsCalendar(value) => SqlExtendedTemporal.EpochNanoseconds(value),
            _ => throw new FormatException("Expected a date, time or timestamp."),
        };
        return exact ? nanos : SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerMicrosecond) * SqlExtendedTemporal.NanosPerMicrosecond;
    }

    /// <summary>Evaluates a difference between compatible temporal types.</summary>
    /// <param name="part">Unit name.</param>
    /// <param name="start">First value.</param>
    /// <param name="end">Second value.</param>
    /// <param name="complete">Count only complete units.</param>
    /// <returns>Signed difference, or SQL null when either endpoint is infinite.</returns>
    private static long? Evaluate(string part, object start, object end, bool complete)
    {
        var unit = Validate(part, start, end);
        if (start is SqlExtendedTemporal { IsInfinite: true } || end is SqlExtendedTemporal { IsInfinite: true })
        {
            return null;
        }

        var (a, b) = Timeline(unit, start, end);
        if (unit <= Unit.Month)
        {
            return Calendar(a, b, unit, complete);
        }

        const long daysPerWeek = 7;

        // The epoch is a Thursday, three days after the start of its week.
        const long mondayOffset = 3;
        if (unit == Unit.Week)
        {
            return checked((long)(complete
                ? (b - a) / (SqlExtendedTemporal.NanosPerDay * daysPerWeek)
                : SqlExtendedTemporal.FloorDivide(Day(b) + mondayOffset, daysPerWeek) - SqlExtendedTemporal.FloorDivide(Day(a) + mondayOffset, daysPerWeek)));
        }

        var scale = unit switch
        {
            Unit.Day => SqlExtendedTemporal.NanosPerDay,
            Unit.Hour => SqlExtendedTemporal.NanosPerHour,
            Unit.Minute => SqlExtendedTemporal.NanosPerMinute,
            Unit.Second => SqlExtendedTemporal.NanosPerSecond,
            Unit.Millisecond => SqlExtendedTemporal.NanosPerMillisecond,
            Unit.Microsecond => SqlExtendedTemporal.NanosPerMicrosecond,
            _ => 1,
        };
        return checked((long)(complete ? (b - a) / scale : SqlExtendedTemporal.FloorDivide(b, scale) - SqlExtendedTemporal.FloorDivide(a, scale)));
    }

    /// <summary>Places both values on the timeline that the unit counts.</summary>
    /// <param name="unit">Counted unit.</param>
    /// <param name="start">First finite value.</param>
    /// <param name="end">Second finite value.</param>
    /// <returns>Comparable nanoseconds.</returns>
    /// <remarks>Days and larger units follow the session calendar. Clock units count elapsed time on the clock grid of the first value.</remarks>
    private static (Int128 Start, Int128 End) Timeline(Unit unit, object start, object end)
    {
        var exact = unit == Unit.Nanosecond;
        if (unit <= Unit.Day || SqlSessionZone.IsInstant(start) != SqlSessionZone.IsInstant(end))
        {
            return (Nanoseconds(SqlSessionZone.Civil(start), exact), Nanoseconds(SqlSessionZone.Civil(end), exact));
        }

        var grid = SqlSessionZone.For(start)?.Offset(start) ?? 0;
        return (Nanoseconds(start, exact) + grid, Nanoseconds(end, exact) + grid);
    }

    /// <summary>Resolves the unit and rejects incompatible operands.</summary>
    /// <param name="part">Unit name.</param>
    /// <param name="start">First value.</param>
    /// <param name="end">Second value.</param>
    /// <returns>Resolved unit.</returns>
    /// <exception cref="FormatException">Invalid unit or values.</exception>
    private static Unit Validate(string part, object start, object end)
    {
        if (!Units.TryGetValue(part, out var unit))
        {
            throw new FormatException("Unsupported date difference unit.");
        }

        return (start is TimeOnly) != (end is TimeOnly) || (start is TimeOnly && unit < Unit.Hour) || SqlExtendedTemporal.Aware(start) != SqlExtendedTemporal.Aware(end)
            ? throw new FormatException("Incompatible temporal values or unit.")
            : unit;
    }

    /// <summary>Finds the epoch day containing an instant.</summary>
    /// <param name="nanos">Signed epoch nanoseconds.</param>
    /// <returns>Epoch day.</returns>
    private static long Day(Int128 nanos) => (long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay);

    /// <summary>Counts year, quarter or month differences.</summary>
    /// <param name="a">Start value.</param>
    /// <param name="b">End value.</param>
    /// <param name="unit">Calendar unit.</param>
    /// <param name="complete">Count complete units.</param>
    /// <returns>Signed count.</returns>
    private static long Calendar(Int128 a, Int128 b, Unit unit, bool complete)
    {
        var first = SqlGregorian.Fields(Day(a));
        var last = SqlGregorian.Fields(Day(b));
        if (complete)
        {
            var sign = a <= b ? 1 : -1;
            var (start, end) = sign > 0 ? (a, b) : (b, a);
            var (from, to) = sign > 0 ? (first, last) : (last, first);
            var months = ((to.Year - from.Year) * SqlGregorian.MonthsPerYear) + to.Month - from.Month;
            if (SqlCalendarMath.ShiftNanoseconds(start, new(checked((int)months), 0, 0), 1) > end)
            {
                months--;
            }

            return sign * (months / MonthsPerUnit(unit));
        }

        var firstMonth = (first.Year * SqlGregorian.MonthsPerYear) + first.Month - 1;
        var lastMonth = (last.Year * SqlGregorian.MonthsPerYear) + last.Month - 1;
        return Boundaries(firstMonth, lastMonth, a, b, unit);
    }

    /// <summary>Counts calendar boundaries crossed between two dates.</summary>
    /// <param name="firstMonth">Start month index.</param>
    /// <param name="lastMonth">End month index.</param>
    /// <param name="a">Start instant.</param>
    /// <param name="b">End instant.</param>
    /// <param name="unit">Calendar unit.</param>
    /// <returns>Signed count.</returns>
    private static long Boundaries(long firstMonth, long lastMonth, Int128 a, Int128 b, Unit unit)
    {
        if (unit == Unit.IsoYear)
        {
            return SqlIsoCalendar.IsoWeek(Day(b)).Year - SqlIsoCalendar.IsoWeek(Day(a)).Year;
        }

        if (unit == Unit.Month)
        {
            return lastMonth - firstMonth;
        }

        var width = MonthsPerUnit(unit);
        return (long)(SqlExtendedTemporal.FloorDivide(lastMonth, width) - SqlExtendedTemporal.FloorDivide(firstMonth, width));
    }

    /// <summary>Finds the number of months in a calendar unit.</summary>
    /// <param name="unit">Month, quarter, year or multi-year unit.</param>
    /// <returns>Months per unit.</returns>
    private static int MonthsPerUnit(Unit unit)
    {
        const int monthsPerQuarter = 3;
        if (unit == Unit.Month)
        {
            return 1;
        }

        if (unit == Unit.Quarter)
        {
            return monthsPerQuarter;
        }

        return unit is Unit.Year or Unit.IsoYear ? SqlGregorian.MonthsPerYear : YearWidth(unit) * SqlGregorian.MonthsPerYear;
    }

    /// <summary>Finds the number of years in a multi-year unit.</summary>
    /// <param name="unit">Decade, century or millennium.</param>
    /// <returns>Years per unit.</returns>
    private static int YearWidth(Unit unit)
    {
        const int decade = 10;
        const int century = 100;
        const int millennium = 1000;
        return unit switch
        {
            Unit.Decade => decade,
            Unit.Century => century,
            _ => millennium,
        };
    }
}
