// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Extracts ISO week and ordinal Gregorian calendar fields.</summary>
internal static class SqlIsoCalendar
{
    /// <summary>Unit aliases.</summary>
    private static readonly FrozenDictionary<string, Field> Fields = new Dictionary<string, Field>(StringComparer.OrdinalIgnoreCase)
    {
        ["WEEK"] = Field.Week, ["W"] = Field.Week, ["WEEKS"] = Field.Week, ["WEEKOFYEAR"] = Field.Week,
        ["ISOYEAR"] = Field.IsoYear, ["YEARWEEK"] = Field.YearWeek,
        ["DOW"] = Field.DayOfWeek, ["DAYOFWEEK"] = Field.DayOfWeek, ["WEEKDAY"] = Field.DayOfWeek,
        ["ISODOW"] = Field.IsoDayOfWeek, ["DOY"] = Field.DayOfYear, ["DAYOFYEAR"] = Field.DayOfYear,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Supported ISO and ordinal fields.</summary>
    private enum Field
    {
        /// <summary>ISO week number.</summary>
        Week = 0,
        /// <summary>ISO week year.</summary>
        IsoYear = 1,
        /// <summary>Combined ISO year and week.</summary>
        YearWeek = 2,
        /// <summary>Sunday-based ordinal.</summary>
        DayOfWeek = 3,
        /// <summary>Monday-based ordinal.</summary>
        IsoDayOfWeek = 4,
        /// <summary>Day within Gregorian year.</summary>
        DayOfYear = 5,
    }

    /// <summary>Recognizes an extraction field or alias.</summary>
    /// <param name="name">Unit.</param>
    /// <returns>Whether recognized.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(string name) => Fields.ContainsKey(name);

    /// <summary>Binds named extraction functions.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Operands.</param>
    /// <returns>Bound reader or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (!Contains(name))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Calendar extraction requires one operand.");
        }

        return row => args[0](row) is { } value ? Evaluate(name, SqlSessionZone.Civil(value), false) : null;
    }

    /// <summary>Extracts a calendar unit or truncates to a supported ISO boundary.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="value">Date or timestamp.</param>
    /// <param name="truncate">Whether to truncate.</param>
    /// <returns>Field or temporal value, or null when extracting from an infinity.</returns>
    /// <exception cref="FormatException">Invalid operand or truncation unit.</exception>
    internal static object? Evaluate(string name, object value, bool truncate)
    {
        if (value is SqlExtendedTemporal { IsInfinite: true })
        {
            // Date truncation returns infinities before reaching ISO fields, so only extraction arrives here.
            return null;
        }

        var field = Fields[name];
        if (value is SqlExtendedTemporal or NanosecondTimestamp or DateTimeOffset)
        {
            return Extended(field, value, truncate);
        }

        var date = value switch
        {
            DateOnly day => day.ToDateTime(TimeOnly.MinValue),
            DateTime stamp => stamp,
            _ => throw new FormatException("ISO fields require a date or timestamp."),
        };
        if (truncate)
        {
            return Truncate(field, date, value is DateOnly);
        }

        const int yearScale = 100;
        const int sunday = 7;
        return field switch
        {
            Field.Week => ISOWeek.GetWeekOfYear(date),
            Field.IsoYear => ISOWeek.GetYear(date),
            Field.YearWeek => (ISOWeek.GetYear(date) * yearScale) + ISOWeek.GetWeekOfYear(date),
            Field.DayOfWeek => (int)date.DayOfWeek,
            Field.IsoDayOfWeek => date.DayOfWeek == DayOfWeek.Sunday ? sunday : (int)date.DayOfWeek,
            _ => date.DayOfYear,
        };
    }

    /// <summary>Finds the ISO week-numbering year and week containing a day.</summary>
    /// <param name="unixDays">Unix epoch days.</param>
    /// <returns>ISO year, one-based ISO week and the first Monday of the ISO year.</returns>
    internal static (long Year, int Week, long FirstMonday) IsoWeek(long unixDays)
    {
        const int weekLength = 7;
        const int thursday = 3;
        const int firstWeekDay = 4;
        var monday = unixDays - MondayIndex(unixDays);
        var (isoYear, _, _) = SqlGregorian.Fields(monday + thursday);
        var januaryFourth = SqlGregorian.Days(isoYear, 1, firstWeekDay);
        var firstMonday = januaryFourth - MondayIndex(januaryFourth);
        return (isoYear, (int)((monday - firstMonday) / weekLength) + 1, firstMonday);
    }

    /// <summary>Locates the zero-based day of the week starting on Monday.</summary>
    /// <param name="unixDays">Unix epoch days.</param>
    /// <returns>Monday-based index.</returns>
    internal static int MondayIndex(long unixDays)
    {
        const int weekLength = 7;
        const int epochThursday = 3;
        var index = (int)((unixDays + epochThursday) % weekLength);
        return index < 0 ? index + weekLength : index;
    }

    /// <summary>Evaluates ISO week fields directly on Unix epoch days.</summary>
    /// <param name="field">Logical field.</param>
    /// <param name="value">Finite date or timestamp.</param>
    /// <param name="truncate">Whether to discard smaller fields.</param>
    /// <returns>Extracted field or temporal boundary.</returns>
    private static object Extended(Field field, object value, bool truncate)
    {
        const int weekLength = 7;
        const int yearScale = 100;
        var days = (long)SqlExtendedTemporal.FloorDivide(SqlExtendedTemporal.EpochNanoseconds(value), SqlExtendedTemporal.NanosPerDay);
        var isoDay = MondayIndex(days);
        var monday = days - isoDay;
        var (isoYear, week, firstMonday) = IsoWeek(days);
        if (truncate)
        {
            var start = field switch
            {
                Field.Week or Field.YearWeek => monday,
                Field.IsoYear => firstMonday,
                _ => days,
            };
            return SqlDateParts.TemporalResult((Int128)start * SqlExtendedTemporal.NanosPerDay, value);
        }

        return field switch
        {
            Field.Week => week,
            Field.IsoYear => SqlExtendedTemporal.CalendarNumber(isoYear),
            Field.YearWeek => SqlExtendedTemporal.CalendarNumber((isoYear * yearScale) + week),
            Field.DayOfWeek => (isoDay + 1) % weekLength,
            Field.IsoDayOfWeek => isoDay + 1,
            _ => (int)(days - SqlGregorian.Days(SqlGregorian.Fields(days).Year, 1, 1)) + 1,
        };
    }

    /// <summary>Finds the beginning of an ISO week or ISO year.</summary>
    /// <param name="field">Bound field.</param>
    /// <param name="date">Source timestamp.</param>
    /// <param name="asDate">Retain date representation.</param>
    /// <returns>Truncated date or timestamp.</returns>
    private static object Truncate(Field field, DateTime date, bool asDate)
    {
        const int weekLength = 7;
        var start = field switch
        {
            Field.Week or Field.YearWeek => DateOnly.FromDateTime(date).ToDateTime(TimeOnly.MinValue)
                .AddDays(-(((int)date.DayOfWeek + weekLength - 1) % weekLength)),
            Field.IsoYear => ISOWeek.ToDateTime(ISOWeek.GetYear(date), 1, DayOfWeek.Monday),
            _ => DateOnly.FromDateTime(date).ToDateTime(TimeOnly.MinValue),
        };

        start = DateTime.SpecifyKind(start, date.Kind);
        return asDate ? DateOnly.FromDateTime(start) : start;
    }
}
