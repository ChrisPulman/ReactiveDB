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

    /// <summary>Evaluates a difference between compatible temporal types.</summary>
    /// <param name="part">Unit name.</param>
    /// <param name="start">First value.</param>
    /// <param name="end">Second value.</param>
    /// <param name="complete">Count only complete units.</param>
    /// <returns>Signed difference.</returns>
    /// <exception cref="FormatException">Invalid unit or values.</exception>
    private static long Evaluate(string part, object start, object end, bool complete)
    {
        if (!Units.TryGetValue(part, out var unit))
        {
            throw new FormatException("Unsupported date difference unit.");
        }

        if ((start is TimeOnly) != (end is TimeOnly) || (start is TimeOnly && unit < Unit.Hour))
        {
            throw new FormatException("Incompatible temporal values or unit.");
        }

        var a = Date(start);
        var b = Date(end);
        a = a.AddTicks(-(a.Ticks % TimeSpan.TicksPerMicrosecond));
        b = b.AddTicks(-(b.Ticks % TimeSpan.TicksPerMicrosecond));
        if (unit <= Unit.Month)
        {
            return Calendar(a, b, unit, complete);
        }

        const long daysPerWeek = 7;
        if (unit == Unit.Week)
        {
            return complete ? (b.Ticks - a.Ticks) / (TimeSpan.TicksPerDay * daysPerWeek) : ((b.Ticks / TimeSpan.TicksPerDay) - (a.Ticks / TimeSpan.TicksPerDay)) / daysPerWeek;
        }

        var ticks = unit switch
        {
            Unit.Day => TimeSpan.TicksPerDay,
            Unit.Hour => TimeSpan.TicksPerHour,
            Unit.Minute => TimeSpan.TicksPerMinute,
            Unit.Second => TimeSpan.TicksPerSecond,
            Unit.Millisecond => TimeSpan.TicksPerMillisecond,
            _ => TimeSpan.TicksPerMicrosecond,
        };
        return complete ? (b.Ticks - a.Ticks) / ticks : (b.Ticks / ticks) - (a.Ticks / ticks);
    }

    /// <summary>Promotes a date or time to a common value.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Comparable timestamp.</returns>
    /// <exception cref="FormatException">Non-temporal input.</exception>
    private static DateTime Date(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTime timestamp => timestamp,
        TimeOnly time => DateOnly.MinValue.ToDateTime(time),
        _ => throw new FormatException("Expected a date, time or timestamp."),
    };

    /// <summary>Counts year, quarter or month differences.</summary>
    /// <param name="a">Start value.</param>
    /// <param name="b">End value.</param>
    /// <param name="unit">Calendar unit.</param>
    /// <param name="complete">Count complete units.</param>
    /// <returns>Signed count.</returns>
    private static long Calendar(DateTime a, DateTime b, Unit unit, bool complete)
    {
        const int monthsPerYear = 12;
        const int monthsPerQuarter = 3;
        const int yearsPerDecade = 10;
        const int yearsPerCentury = 100;
        const int yearsPerMillennium = 1000;
        if (complete)
        {
            var sign = a <= b ? 1 : -1;
            var start = sign > 0 ? a : b;
            var end = sign > 0 ? b : a;
            var months = ((end.Year - start.Year) * monthsPerYear) + end.Month - start.Month;
            if (start.AddMonths(months) > end)
            {
                months--;
            }

            return sign * (unit switch
            {
                Unit.Year or Unit.IsoYear => months / monthsPerYear,
                Unit.Decade => months / (monthsPerYear * yearsPerDecade),
                Unit.Century => months / (monthsPerYear * yearsPerCentury),
                Unit.Millennium => months / (monthsPerYear * yearsPerMillennium),
                Unit.Quarter => months / monthsPerQuarter,
                _ => months,
            });
        }

        var first = (a.Year * monthsPerYear) + a.Month - 1;
        var last = (b.Year * monthsPerYear) + b.Month - 1;
        return unit switch
        {
            Unit.Year => b.Year - a.Year,
            Unit.IsoYear => System.Globalization.ISOWeek.GetYear(b) - System.Globalization.ISOWeek.GetYear(a),
            Unit.Decade => (b.Year / yearsPerDecade) - (a.Year / yearsPerDecade),
            Unit.Century => (b.Year / yearsPerCentury) - (a.Year / yearsPerCentury),
            Unit.Millennium => (b.Year / yearsPerMillennium) - (a.Year / yearsPerMillennium),
            Unit.Quarter => (last / monthsPerQuarter) - (first / monthsPerQuarter),
            _ => last - first,
        };
    }
}
