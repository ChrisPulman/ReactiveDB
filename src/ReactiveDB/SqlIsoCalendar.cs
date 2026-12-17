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

        return row => args[0](row) is { } value ? Evaluate(name, value, false) : null;
    }

    /// <summary>Extracts a calendar unit or truncates to a supported ISO boundary.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="value">Date or timestamp.</param>
    /// <param name="truncate">Whether to truncate.</param>
    /// <returns>Field or temporal value.</returns>
    /// <exception cref="FormatException">Invalid operand or truncation unit.</exception>
    internal static object Evaluate(string name, object value, bool truncate)
    {
        var date = value switch
        {
            DateOnly day => day.ToDateTime(TimeOnly.MinValue),
            DateTime stamp => stamp,
            _ => throw new FormatException("ISO fields require a date or timestamp."),
        };
        var field = Fields[name];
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
