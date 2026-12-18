// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Calendar extraction and truncation using Gregorian calendar fields.</summary>
internal static class SqlDateParts
{
    /// <summary>Supported calendar fields.</summary>
    private static readonly Dictionary<string, DateField> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Y"] = DateField.Year,
        ["YR"] = DateField.Year,
        ["YRS"] = DateField.Year,
        ["MON"] = DateField.Month,
        ["MONS"] = DateField.Month,
        ["D"] = DateField.Day,
        ["DAYOFMONTH"] = DateField.Day,
        ["H"] = DateField.Hour,
        ["HR"] = DateField.Hour,
        ["HRS"] = DateField.Hour,
        ["M"] = DateField.Minute,
        ["MIN"] = DateField.Minute,
        ["MINS"] = DateField.Minute,
        ["S"] = DateField.Second,
        ["SEC"] = DateField.Second,
        ["SECS"] = DateField.Second,
        ["MSEC"] = DateField.Millisecond,
        ["MSECS"] = DateField.Millisecond,
        ["MSECOND"] = DateField.Millisecond,
        ["MSECONDS"] = DateField.Millisecond,
        ["USEC"] = DateField.Microsecond,
        ["USECS"] = DateField.Microsecond,
        ["USECOND"] = DateField.Microsecond,
        ["USECONDS"] = DateField.Microsecond,
        ["YEAR"] = DateField.Year,
        ["YEARS"] = DateField.Year,
        ["QUARTER"] = DateField.Quarter,
        ["QUARTERS"] = DateField.Quarter,
        ["MONTH"] = DateField.Month,
        ["MONTHS"] = DateField.Month,
        ["DAY"] = DateField.Day,
        ["DAYS"] = DateField.Day,
        ["HOUR"] = DateField.Hour,
        ["HOURS"] = DateField.Hour,
        ["MINUTE"] = DateField.Minute,
        ["MINUTES"] = DateField.Minute,
        ["SECOND"] = DateField.Second,
        ["SECONDS"] = DateField.Second,
        ["MILLISECOND"] = DateField.Millisecond,
        ["MILLISECONDS"] = DateField.Millisecond,
        ["MS"] = DateField.Millisecond,
        ["MICROSECOND"] = DateField.Microsecond,
        ["MICROSECONDS"] = DateField.Microsecond,
        ["US"] = DateField.Microsecond,
    };

    /// <summary>Supported calendar field identifiers.</summary>
    private enum DateField
    {
        /// <summary>The Year field.</summary>
        Year = 0,
        /// <summary>The Quarter field.</summary>
        Quarter = 1,
        /// <summary>The Month field.</summary>
        Month = 2,
        /// <summary>The Day field.</summary>
        Day = 3,
        /// <summary>The Hour field.</summary>
        Hour = 4,
        /// <summary>The Minute field.</summary>
        Minute = 5,
        /// <summary>The Second field.</summary>
        Second = 6,
        /// <summary>Second plus fractional milliseconds.</summary>
        Millisecond = 7,
        /// <summary>Second plus fractional microseconds.</summary>
        Microsecond = 8,
    }

    /// <summary>Binds a date function.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Operands.</param>
    /// <returns>Selector or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args) =>
        name switch
        {
            "TIMEZONE" => SqlTimezone.Bind(args),
            "DATE_ADD" => SqlDateAdd.Bind(args),
            _ => BindCore(name, args),
        };

    /// <summary>Validates calendar and interval field aliases without evaluating data.</summary>
    /// <param name="name">Requested field.</param>
    /// <returns>Whether recognized.</returns>
    internal static bool IsField(string name) => SqlOffsetParts.Contains(name) || Units.ContainsKey(name) || SqlIntervalFields.Contains(name)
        || SqlIsoCalendar.Contains(name) || SqlEpoch.IsJulian(name);

    /// <summary>Evaluates one calendar operation.</summary>
    /// <param name="unit">Singular or plural unit.</param>
    /// <param name="value">Date operand.</param>
    /// <param name="truncate">Whether to truncate.</param>
    /// <returns>Calendar result.</returns>
    /// <exception cref="FormatException">Invalid unit or operand.</exception>
    internal static object Evaluate(string unit, object value, bool truncate)
    {
        if (value is TimeWithOffset offsetClock)
        {
            return truncate ? throw new FormatException("Offset clock truncation is unsupported.") : SqlOffsetParts.Evaluate(unit, offsetClock);
        }

        if (SqlEpoch.IsJulian(unit))
        {
            return truncate ? Calendar("DAY", value, true) : SqlEpoch.Julian(value);
        }

        if (value is not Interval && unit.Equals("epoch", StringComparison.OrdinalIgnoreCase))
        {
            return truncate ? Calendar("SECOND", value, true) : SqlEpoch.Seconds(value);
        }

        return Calendar(unit, value, truncate);
    }

    /// <summary>Binds the remaining temporal function vocabulary.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    private static Func<T, object?>? BindCore<T>(string name, List<Func<T, object?>> args)
    {
        if (SqlEpoch.Supports(name))
        {
            return SqlEpoch.Bind(name, args);
        }

        if (SqlTemporalConstructor.Supports(name))
        {
            return SqlTemporalConstructor.Bind(name, args);
        }

        if (SqlDateDifference.Supports(name))
        {
            return SqlDateDifference.Bind(name, args);
        }

        if (name is not ("DATE_PART" or "DATEPART" or "DATE_TRUNC" or "DATETRUNC"))
        {
            return SqlIsoCalendar.Bind(name, args) ?? BindField(name, args);
        }

        if (args.Count != 2)
        {
            throw new FormatException($"{name} requires two arguments.");
        }

        return row => args[0](row) is { } unit && args[1](row) is { } value
            ? Evaluate(SqlMath.Text(unit)!, value, name is "DATE_TRUNC" or "DATETRUNC")
            : null;
    }

    /// <summary>Resolves calendar, clock and interval fields after normalizing fractional fields.</summary>
    /// <param name="unit">Calendar unit.</param>
    /// <param name="value">Temporal operand.</param>
    /// <param name="truncate">Whether to truncate.</param>
    /// <returns>Extracted field or truncated value.</returns>
    /// <exception cref="FormatException">Unknown field or unsupported operand.</exception>
    private static object Calendar(string unit, object value, bool truncate)
    {
        const int monthsPerQuarter = 3;
        if (value is Interval duration)
        {
            return SqlIntervalFields.Evaluate(unit, duration, truncate);
        }

        if (value is TimeOnly clock)
        {
            return Clock(unit, clock, truncate);
        }

        if (SqlIsoCalendar.Contains(unit))
        {
            return SqlIsoCalendar.Evaluate(unit, value, truncate);
        }

        var date = value switch
        {
            DateOnly day => day.ToDateTime(TimeOnly.MinValue),
            DateTime timestamp => timestamp,
            _ => throw new FormatException("Date functions require DATE or TIMESTAMP operands."),
        };
        if (!Units.TryGetValue(unit, out var field))
        {
            return SqlLargeCalendar.Evaluate(unit, date, value is DateOnly, truncate);
        }

        if (truncate)
        {
            var ticks = field switch
            {
                DateField.Year => new DateOnly(date.Year, 1, 1).ToDateTime(TimeOnly.MinValue).Ticks,
                DateField.Quarter => new DateOnly(date.Year, ((date.Month - 1) / monthsPerQuarter * monthsPerQuarter) + 1, 1).ToDateTime(TimeOnly.MinValue).Ticks,
                DateField.Month => new DateOnly(date.Year, date.Month, 1).ToDateTime(TimeOnly.MinValue).Ticks,
                DateField.Day => date.Ticks / TimeSpan.TicksPerDay * TimeSpan.TicksPerDay,
                DateField.Hour => date.Ticks / TimeSpan.TicksPerHour * TimeSpan.TicksPerHour,
                DateField.Minute => date.Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute,
                DateField.Second => date.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond,
                DateField.Millisecond => date.Ticks / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond,
                _ => date.Ticks / TimeSpan.TicksPerMicrosecond * TimeSpan.TicksPerMicrosecond,
            };
            var result = new DateTime(ticks, date.Kind);
            return value is DateOnly ? (object)DateOnly.FromDateTime(result) : result;
        }

        return field switch
        {
            DateField.Year => date.Year,
            DateField.Quarter => ((date.Month - 1) / monthsPerQuarter) + 1,
            DateField.Month => date.Month,
            DateField.Day => date.Day,
            DateField.Hour => date.Hour,
            DateField.Minute => date.Minute,
            DateField.Second => date.Second,
            DateField.Millisecond => (int)((date.Ticks % TimeSpan.TicksPerMinute) / TimeSpan.TicksPerMillisecond),
            _ => (int)((date.Ticks % TimeSpan.TicksPerMinute) / TimeSpan.TicksPerMicrosecond),
        };
    }

    /// <summary>Extracts or truncates a clock-only value.</summary>
    /// <param name="unit">Requested field.</param>
    /// <param name="clock">Clock.</param>
    /// <param name="truncate">Discard smaller fields.</param>
    /// <returns>Number or truncated clock.</returns>
    /// <exception cref="FormatException">Unsupported clock field.</exception>
    private static object Clock(string unit, TimeOnly clock, bool truncate)
    {
        if (!Units.TryGetValue(unit, out var field) || field < DateField.Hour)
        {
            throw new FormatException("Unsupported time field.");
        }

        var ticks = field switch
        {
            DateField.Hour => TimeSpan.TicksPerHour,
            DateField.Minute => TimeSpan.TicksPerMinute,
            DateField.Second => TimeSpan.TicksPerSecond,
            DateField.Millisecond => TimeSpan.TicksPerMillisecond,
            _ => TimeSpan.TicksPerMicrosecond,
        };
        return truncate ? new TimeOnly(clock.Ticks / ticks * ticks) : field switch
        {
            DateField.Hour => clock.Hour,
            DateField.Minute => clock.Minute,
            DateField.Second => clock.Second,
            _ => (int)((clock.Ticks % TimeSpan.TicksPerMinute) / ticks),
        };
    }

    /// <summary>Binds a named field extractor before evaluating rows.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Selector or null for unrelated functions.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    private static Func<T, object?>? BindField<T>(string name, List<Func<T, object?>> args)
    {
        if (!SqlIntervalFields.Named(name))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        var read = args[0];
        var extract = SqlIntervalFields.Reader(name);
        return row => read(row) switch
        {
            null => null,
            Interval duration => extract(duration),
            var value => Evaluate(name, value, false),
        };
    }
}
