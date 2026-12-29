// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Extracts and truncates the independent components of a calendar interval.</summary>
internal static class SqlIntervalFields
{
    /// <summary>Months in a year.</summary>
    private const int Year = 12;

    /// <summary>Months in a quarter.</summary>
    private const int Quarter = 3;

    /// <summary>Days in a week.</summary>
    private const int Week = 7;

    /// <summary>Elapsed microseconds in a minute.</summary>
    private const long Minute = TimeSpan.MicrosecondsPerMinute;

    /// <summary>Elapsed microseconds in an hour.</summary>
    private const long Hour = TimeSpan.MicrosecondsPerHour;

    /// <summary>Unit aliases share the same extraction and truncation operations.</summary>
    private static readonly FrozenDictionary<string, Field> Fields = Create();

    /// <summary>Function identifiers independent of unit aliases.</summary>
    private static readonly FrozenSet<string> Functions = new[]
    {
        "ERA", "MILLENNIUM", "CENTURY", "DECADE", "YEAR", "QUARTER", "MONTH", "DAY", "HOUR", "MINUTE", "SECOND", "MILLISECOND", "MICROSECOND", "EPOCH",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Checks whether a unit alias is recognized.</summary>
    /// <param name="name">Requested unit.</param>
    /// <returns>Whether supported.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Contains(string name) => Fields.ContainsKey(name);

    /// <summary>Recognizes scalar field names without claiming short aliases such as min.</summary>
    /// <param name="name">Uppercase function identifier.</param>
    /// <returns>Whether to bind a direct extraction.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Named(string name) => Functions.Contains(name);

    /// <summary>Resolves a known unit once for direct calls.</summary>
    /// <param name="name">Canonical unit name.</param>
    /// <returns>Field reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Func<Interval, object> Reader(string name) => Fields[name].Read;

    /// <summary>Evaluates a dynamic field name.</summary>
    /// <param name="unit">Unit or alias.</param>
    /// <param name="value">Interval operand.</param>
    /// <param name="truncate">Whether to discard finer units.</param>
    /// <returns>Extracted scalar or truncated interval.</returns>
    /// <exception cref="FormatException">The field is unsupported.</exception>
    internal static object Evaluate(string unit, Interval value, bool truncate)
    {
        if (!Fields.TryGetValue(unit, out var field))
        {
            throw new FormatException($"Unsupported interval field '{unit}'.");
        }

        return truncate ? field.Truncate(value) : field.Read(value);
    }

    /// <summary>Creates case-insensitive bindings for interval units.</summary>
    /// <returns>Immutable unit map.</returns>
    private static FrozenDictionary<string, Field> Create()
    {
        const int decade = 10;
        const int century = 100;
        const int millennium = 1000;
        var fields = new Dictionary<string, Field>(StringComparer.OrdinalIgnoreCase);
        Register(new(static _ => throw NoEra(), static _ => throw NoEra()), "era");
        Register(Years(millennium), "millennium", "millenniums", "millennia", "millenium", "mil", "mils");
        Register(Years(century), "century", "centuries", "cent", "c");
        Register(Years(decade), "decade", "decades", "dec", "decs");
        Register(Years(1), "year", "years", "yr", "yrs", "y");
        Register(new(static v => (long)(v.Months % Year / Quarter) + 1, static v => new(v.Months / Quarter * Quarter, 0, 0)), "quarter", "quarters");
        Register(new(static v => (long)(v.Months % Year), static v => new(v.Months, 0, 0)), "month", "months", "mon", "mons");
        Register(new(static _ => throw new FormatException("Intervals have no week number."), static v => new(v.Months, v.Days / Week * Week, 0)), "week", "weeks", "w");
        Register(new(static v => (long)v.Days, static v => new(v.Months, v.Days, 0)), "day", "days", "d", "dayofmonth");
        Register(new(static v => v.Microseconds / Hour, static v => Trim(v, Hour)), "hour", "hours", "hr", "hrs", "h");
        Register(new(static v => v.Microseconds % Hour / Minute, static v => Trim(v, Minute)), "minute", "minutes", "min", "mins", "m");
        Register(Seconds(TimeSpan.MicrosecondsPerSecond), "second", "seconds", "sec", "secs", "s");
        Register(Seconds(TimeSpan.MicrosecondsPerMillisecond), "millisecond", "milliseconds", "ms", "msec", "msecs", "msecond", "mseconds");
        Register(Seconds(1), "microsecond", "microseconds", "us", "usec", "usecs", "usecond", "useconds");
        Register(new(Epoch, static v => Trim(v, TimeSpan.MicrosecondsPerSecond)), "epoch");
        return fields.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        void Register(Field field, params ReadOnlySpan<string> names)
        {
            foreach (var name in names)
            {
                fields.Add(name, field);
            }
        }
    }

    /// <summary>Reports a calendar field that a duration does not have.</summary>
    /// <returns>Binding error.</returns>
    private static FormatException NoEra() => new("Intervals have no era.");

    /// <summary>Builds a calendar field with a whole-year resolution.</summary>
    /// <param name="years">Years per unit.</param>
    /// <returns>Calendar operations.</returns>
    private static Field Years(int years)
    {
        var months = years * Year;
        return new(v => (long)v.Months / months, v => new(v.Months / months * months, 0, 0));
    }

    /// <summary>Builds a field measured within the current minute.</summary>
    /// <param name="scale">Microseconds per unit.</param>
    /// <returns>Clock operations.</returns>
    private static Field Seconds(long scale) => new(v => v.Microseconds % Minute / scale, v => Trim(v, scale));

    /// <summary>Drops smaller elapsed units toward zero.</summary>
    /// <param name="value">Input interval.</param>
    /// <param name="scale">Elapsed resolution.</param>
    /// <returns>Interval retaining its original calendar components.</returns>
    private static Interval Trim(Interval value, long scale) => value with { Microseconds = value.Microseconds / scale * scale };

    /// <summary>Converts calendar components to elapsed seconds using a mean Julian year.</summary>
    /// <param name="value">Input interval.</param>
    /// <returns>Seconds including fractional microseconds.</returns>
    private static object Epoch(Interval value)
    {
        const double daysPerYear = 365.25;
        const int daysPerMonth = 30;
        var (years, months) = Math.DivRem(value.Months, Year);
        var days = (years * daysPerYear) + (months * daysPerMonth) + value.Days;
        return (days * TimeSpan.SecondsPerDay) + ((double)value.Microseconds / TimeSpan.MicrosecondsPerSecond);
    }

    /// <summary>Bound operations for one field.</summary>
    /// <param name="Read">Extracts a numeric part.</param>
    /// <param name="Truncate">Discards finer units.</param>
    private readonly record struct Field(Func<Interval, object> Read, Func<Interval, Interval> Truncate);
}
