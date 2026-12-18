// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Constructs independent interval components from numeric units.</summary>
internal static class SqlIntervalConstructor
{
    /// <summary>Month units.</summary>
    private const int Months = 0;

    /// <summary>Day units.</summary>
    private const int Days = 1;

    /// <summary>Elapsed units.</summary>
    private const int Micros = 2;

    /// <summary>Static unit descriptors.</summary>
    private static readonly FrozenDictionary<string, (int Part, long Scale, bool Fractional)> Units = new Dictionary<string, (int Part, long Scale, bool Fractional)>(StringComparer.Ordinal)
    {
        ["TO_MILLENNIA"] = (Months, 12_000, false),
        ["TO_CENTURIES"] = (Months, 1200, false),
        ["TO_DECADES"] = (Months, 120, false),
        ["TO_YEARS"] = (Months, 12, false),
        ["TO_QUARTERS"] = (Months, 3, false),
        ["TO_MONTHS"] = (Months, 1, false),
        ["TO_WEEKS"] = (Days, 7, false),
        ["TO_DAYS"] = (Days, 1, false),
        ["TO_HOURS"] = (Micros, TimeSpan.MicrosecondsPerHour, false),
        ["TO_MINUTES"] = (Micros, TimeSpan.MicrosecondsPerMinute, false),
        ["TO_SECONDS"] = (Micros, TimeSpan.MicrosecondsPerSecond, true),
        ["TO_MILLISECONDS"] = (Micros, TimeSpan.MicrosecondsPerMillisecond, true),
        ["TO_MICROSECONDS"] = (Micros, 1, false),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Bound integer conversion shared across rows.</summary>
    private static readonly Func<object, object?> Integer = SqlCast.Resolve("BIGINT");

    /// <summary>Identifies interval constructors.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <returns>Whether supported.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string name) => name == "NORMALIZED_INTERVAL" || Units.ContainsKey(name);

    /// <summary>Binds a constructor once per expression.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Constructor.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Interval accessor.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count != 1)
        {
            throw new FormatException("Interval constructors require one operand.");
        }

        if (name == "NORMALIZED_INTERVAL")
        {
            return row => args[0](row) is { } value ? Normalize(value) : null;
        }

        var unit = Units[name];
        return row => args[0](row) is { } value ? Create(value, unit) : null;
    }

    /// <summary>Carries elapsed days and thirty-day months with nonnegative remainders.</summary>
    /// <param name="value">Interval operand.</param>
    /// <returns>The normalized interval.</returns>
    /// <exception cref="FormatException">Invalid operand.</exception>
    private static Interval Normalize(object value)
    {
        if (value is not Interval interval)
        {
            throw new FormatException("Expected an interval.");
        }

        const long microsecondsPerDay = 86_400_000_000;
        const int daysPerMonth = 30;
        var days = (long)interval.Days + (interval.Microseconds / microsecondsPerDay);
        var micros = interval.Microseconds % microsecondsPerDay;
        if (micros < 0)
        {
            micros += microsecondsPerDay;
            days--;
        }

        var months = interval.Months + (days / daysPerMonth);
        days %= daysPerMonth;
        if (days < 0)
        {
            days += daysPerMonth;
            months--;
        }

        var boundedMonths = (int)Math.Clamp(months, int.MinValue, int.MaxValue);
        days += (months - boundedMonths) * daysPerMonth;
        var boundedDays = (int)Math.Clamp(days, int.MinValue, int.MaxValue);
        var remainingDays = days - boundedDays;
        const long maxDays = (long.MaxValue / microsecondsPerDay) - 1;
        if (remainingDays > maxDays)
        {
            micros = long.MaxValue;
        }
        else if (remainingDays < -maxDays)
        {
            micros = long.MinValue;
        }
        else
        {
            micros += remainingDays * microsecondsPerDay;
        }

        return new(boundedMonths, boundedDays, micros);
    }

    /// <summary>Rounds numeric arguments before checking component bounds.</summary>
    /// <param name="value">Input scalar.</param>
    /// <param name="unit">Unit descriptor.</param>
    /// <returns>Interval.</returns>
    /// <exception cref="FormatException">Invalid input or component overflow.</exception>
    private static Interval Create(object value, (int Part, long Scale, bool Fractional) unit)
    {
        try
        {
            var number = unit.Fractional
                ? decimal.Round(SqlWideMath.ToDecimal(value) * unit.Scale, 0, MidpointRounding.AwayFromZero)
                : checked((decimal)(long)(Integer(value) ?? throw new FormatException("Expected an integer.")) * unit.Scale);
            return unit.Part switch
            {
                Months => new(checked((int)number), 0, 0),
                Days => new(0, checked((int)number), 0),
                _ => new(0, 0, checked((long)number)),
            };
        }
        catch (Exception error) when (error is OverflowException or InvalidCastException)
        {
            throw new FormatException("Interval component is outside its supported range.", error);
        }
    }
}
