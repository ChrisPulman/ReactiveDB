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

    /// <summary>Gets the basic aliases accepted as unary calendar extractors.</summary>
    internal static IEnumerable<string> FunctionNames => Units.Keys;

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
    internal static object? Evaluate(string unit, object value, bool truncate)
    {
        if (value is SqlExtendedTemporal { IsInfinite: true })
        {
            return truncate ? value : null;
        }

        if (value is TimeWithOffset offsetClock)
        {
            return truncate ? throw new FormatException("Offset clock truncation is unsupported.") : SqlOffsetParts.Evaluate(unit, offsetClock);
        }

        return Zoned(unit, value, truncate) ?? Unzoned(unit, value, truncate);
    }

    /// <summary>Restores the logical temporal precision after truncation.</summary>
    /// <param name="nanos">Truncated epoch nanoseconds.</param>
    /// <param name="source">Original typed value.</param>
    /// <returns>Truncated date or timestamp.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object TemporalResult(Int128 nanos, object source) => SqlExtendedTemporal.Finite(nanos, source switch
    {
        SqlExtendedTemporal extended => extended.Unit,
        NanosecondTimestamp => SqlTemporalUnit.Nanosecond,
        DateOnly => SqlTemporalUnit.Date,
        DateTimeOffset => SqlTemporalUnit.Instant,
        _ => SqlTemporalUnit.Microsecond,
    });

    /// <summary>Evaluates operations that depend on the session time zone.</summary>
    /// <param name="unit">Requested field.</param>
    /// <param name="value">Finite operand.</param>
    /// <param name="truncate">Whether to truncate.</param>
    /// <returns>Calendar result, or null when the zone has no influence.</returns>
    private static object? Zoned(string unit, object value, bool truncate)
    {
        if (!truncate && SqlOffsetParts.Contains(unit) && SqlSessionZone.IsInstant(value))
        {
            return SqlSessionZone.OffsetField(unit, value);
        }

        if (SqlSessionZone.For(value) is not { } zone || (!truncate && IsEpoch(unit)))
        {
            return null;
        }

        var field = Unzoned(unit, zone.Render(value), truncate)!;
        return truncate ? zone.Restore(field, value) : field;
    }

    /// <summary>Evaluates one operation on the fields that the value holds.</summary>
    /// <param name="unit">Requested field.</param>
    /// <param name="value">Finite operand.</param>
    /// <param name="truncate">Whether to truncate.</param>
    /// <returns>Calendar result.</returns>
    private static object? Unzoned(string unit, object value, bool truncate)
    {
        if (SqlEpoch.IsJulian(unit))
        {
            return truncate ? Calendar("DAY", value, true) : SqlEpoch.Julian(value);
        }

        if (value is not Interval && IsEpoch(unit))
        {
            return truncate ? Calendar("SECOND", value, true) : SqlEpoch.Seconds(value);
        }

        return Calendar(unit, value, truncate);
    }

    /// <summary>Identifies the absolute epoch field.</summary>
    /// <param name="unit">Requested field.</param>
    /// <returns>Whether the field counts from the epoch.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsEpoch(string unit) => unit.Equals("epoch", StringComparison.OrdinalIgnoreCase);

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
    private static object? Calendar(string unit, object value, bool truncate)
    {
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

        if (SqlExtendedTemporal.IsCalendar(value))
        {
            return GregorianCalendar(unit, value, truncate);
        }

        throw new FormatException("Date functions require DATE or TIMESTAMP operands.");
    }

    /// <summary>Extracts or truncates Gregorian fields without restricting the source year.</summary>
    /// <param name="unit">Calendar unit.</param>
    /// <param name="value">Temporal value.</param>
    /// <param name="truncate">Whether to discard smaller fields.</param>
    /// <returns>Calendar field or temporal boundary.</returns>
    private static object GregorianCalendar(string unit, object value, bool truncate)
    {
        var nanos = SqlExtendedTemporal.EpochNanoseconds(value);
        var days = (long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay);
        var calendar = SqlGregorian.Fields(days);
        if (!Units.TryGetValue(unit, out var field))
        {
            return value switch
            {
                DateOnly date => SqlLargeCalendar.Evaluate(unit, date.ToDateTime(TimeOnly.MinValue), true, truncate),
                DateTime date => SqlLargeCalendar.Evaluate(unit, date, false, truncate),
                _ => SqlLargeCalendar.Extended(unit, value, calendar.Year, truncate),
            };
        }

        return truncate
            ? TemporalResult(GregorianBoundary(field, nanos, calendar.Year, calendar.Month), value)
            : GregorianField(field, calendar, (long)(nanos - ((Int128)days * SqlExtendedTemporal.NanosPerDay)));
    }

    /// <summary>Returns the first nanosecond belonging to the selected calendar field.</summary>
    /// <param name="field">Logical field.</param>
    /// <param name="nanos">Epoch nanoseconds.</param>
    /// <param name="year">Astronomical year.</param>
    /// <param name="month">One-based month.</param>
    /// <returns>Boundary epoch nanoseconds.</returns>
    private static Int128 GregorianBoundary(DateField field, Int128 nanos, long year, int month)
    {
        const int monthsPerQuarter = 3;
        var scale = field switch
        {
            DateField.Hour => SqlExtendedTemporal.NanosPerHour,
            DateField.Minute => SqlExtendedTemporal.NanosPerMinute,
            DateField.Second => SqlExtendedTemporal.NanosPerSecond,
            DateField.Millisecond => SqlExtendedTemporal.NanosPerMillisecond,
            DateField.Microsecond => SqlExtendedTemporal.NanosPerMicrosecond,
            _ => SqlExtendedTemporal.NanosPerDay,
        };
        return field switch
        {
            DateField.Year => (Int128)SqlGregorian.Days(year, 1, 1) * scale,
            DateField.Quarter => (Int128)SqlGregorian.Days(year, (((month - 1) / monthsPerQuarter) * monthsPerQuarter) + 1, 1) * scale,
            DateField.Month => (Int128)SqlGregorian.Days(year, month, 1) * scale,
            _ => SqlExtendedTemporal.FloorDivide(nanos, scale) * scale,
        };
    }

    /// <summary>Reads one field from decomposed Gregorian calendar and clock values.</summary>
    /// <param name="field">Logical field.</param>
    /// <param name="calendar">Calendar fields.</param>
    /// <param name="clock">Nanoseconds since midnight.</param>
    /// <returns>Extracted field.</returns>
    private static object GregorianField(DateField field, (long Year, int Month, int Day) calendar, long clock)
    {
        const int monthsPerQuarter = 3;
        var withinMinute = clock % SqlExtendedTemporal.NanosPerMinute;
        return field switch
        {
            DateField.Year => SqlExtendedTemporal.CalendarNumber(calendar.Year),
            DateField.Quarter => ((calendar.Month - 1) / monthsPerQuarter) + 1,
            DateField.Month => calendar.Month,
            DateField.Day => calendar.Day,
            DateField.Hour => (int)(clock / SqlExtendedTemporal.NanosPerHour),
            DateField.Minute => (int)((clock % SqlExtendedTemporal.NanosPerHour) / SqlExtendedTemporal.NanosPerMinute),
            DateField.Second => (int)(withinMinute / SqlExtendedTemporal.NanosPerSecond),
            DateField.Millisecond => (int)(withinMinute / SqlExtendedTemporal.NanosPerMillisecond),
            _ => (int)(withinMinute / SqlExtendedTemporal.NanosPerMicrosecond),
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
