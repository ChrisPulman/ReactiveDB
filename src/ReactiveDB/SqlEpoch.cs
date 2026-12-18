// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Converts temporal values to and from Unix epoch units.</summary>
internal static class SqlEpoch
{
    /// <summary>Name of the seconds conversion.</summary>
    private const string EpochName = "EPOCH";

    /// <summary>Name of the millisecond conversion.</summary>
    private const string MillisecondsName = "EPOCH_MS";

    /// <summary>Nanoseconds in one tick.</summary>
    private const int NanosPerTick = 100;

    /// <summary>Microseconds in one millisecond.</summary>
    private const int MicrosPerMillisecond = 1000;

    /// <summary>Nanoseconds in one microsecond.</summary>
    private const int NanosPerMicrosecond = 1000;

    /// <summary>Half a millisecond in ticks.</summary>
    private const long HalfMillisecondTicks = TimeSpan.TicksPerMillisecond / 2;

    /// <summary>Recognizes supported epoch function names.</summary>
    /// <param name="name">Uppercase SQL function.</param>
    /// <returns>Whether the name is supported.</returns>
    internal static bool Supports(string name) => name is EpochName or MillisecondsName or "EPOCH_US" or "EPOCH_NS" or "TO_TIMESTAMP";

    /// <summary>Binds one epoch conversion.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound selector.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count != 1)
        {
            throw new FormatException($"{name} requires one argument.");
        }

        var read = args[0];
        return row => read(row) is { } value ? Evaluate(name, value) : null;
    }

    /// <summary>Recognizes the Julian day field and its short spelling.</summary>
    /// <param name="unit">Field name.</param>
    /// <returns>Whether this is a Julian day.</returns>
    internal static bool IsJulian(string unit) => unit.Equals("julian", StringComparison.OrdinalIgnoreCase) || unit.Equals("jd", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads a midnight-based Julian day, retaining fractional days for timestamps.</summary>
    /// <param name="value">Date or timestamp.</param>
    /// <returns>Julian day number.</returns>
    /// <exception cref="FormatException">A date component is required.</exception>
    internal static object Julian(object value)
    {
        const int firstDay = 1_721_426;
        return value switch
        {
            DateOnly day => (double)(day.DayNumber + firstDay),
            DateTime timestamp => DateOnly.FromDateTime(timestamp).DayNumber + firstDay + ((double)TimeOnly.FromDateTime(timestamp).Ticks / TimeSpan.TicksPerDay),
            _ => throw new FormatException("Julian day requires a DATE or TIMESTAMP."),
        };
    }

    /// <summary>Returns fractional seconds for a temporal value.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Elapsed seconds.</returns>
    internal static object Seconds(object value)
    {
        if (value is Interval interval)
        {
            return SqlIntervalFields.Reader(EpochName)(interval);
        }

        return value is NanosecondTimestamp nanos
            ? (double)nanos.NanosecondsSinceUnixEpoch / (TimeSpan.TicksPerSecond * NanosPerTick)
            : (double)Ticks(value) / TimeSpan.TicksPerSecond;
    }

    /// <summary>Converts a scalar value according to the requested unit.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="value">Non-null input.</param>
    /// <returns>Epoch count or timestamp.</returns>
    private static object Evaluate(string name, object value)
    {
        if (name == "TO_TIMESTAMP")
        {
            return Timestamp(value, false);
        }

        if (name == MillisecondsName && Integer(value))
        {
            return Timestamp(value, true);
        }

        return name == EpochName ? Seconds(value) : Units(name, value);
    }

    /// <summary>Returns integer units, with checked range.</summary>
    /// <param name="name">Requested unit.</param>
    /// <param name="value">Temporal value.</param>
    /// <returns>Unit count.</returns>
    private static long Units(string name, object value)
    {
        if (value is Interval interval)
        {
            return name switch
            {
                MillisecondsName => checked((long)(((interval.Magnitude - interval.Microseconds) / MicrosPerMillisecond) + (interval.Microseconds / MicrosPerMillisecond))),
                "EPOCH_US" => checked((long)interval.Magnitude),
                _ => checked((long)(interval.Magnitude * NanosPerMicrosecond)),
            };
        }

        if (value is NanosecondTimestamp nanos)
        {
            return NanosecondUnits(name, nanos);
        }

        var ticks = Ticks(value);
        return name switch
        {
            MillisecondsName when value is DateTime => RoundMilliseconds(ticks),
            MillisecondsName => ticks / TimeSpan.TicksPerMillisecond,
            "EPOCH_US" when value is DateTime => (long)FloorDivide(ticks, TimeSpan.TicksPerMicrosecond),
            "EPOCH_US" => ticks / TimeSpan.TicksPerMicrosecond,
            _ => checked(ticks * NanosPerTick),
        };
    }

    /// <summary>Converts exact nanoseconds without a tick intermediate.</summary>
    /// <param name="name">Requested unit.</param>
    /// <param name="value">Nanosecond timestamp.</param>
    /// <returns>Checked integral epoch count.</returns>
    private static long NanosecondUnits(string name, NanosecondTimestamp value)
    {
        var nanos = value.NanosecondsSinceUnixEpoch;
        if (name == "EPOCH_US")
        {
            return checked((long)FloorDivide(nanos, NanosPerMicrosecond));
        }

        if (name == MillisecondsName)
        {
            const int nanosPerMillisecond = 1_000_000;
            const int halfMillisecond = 500_000;
            var quotient = nanos / nanosPerMillisecond;
            var remainder = nanos % nanosPerMillisecond;
            return checked((long)(quotient + (Int128.Abs(remainder) >= halfMillisecond ? Int128.Sign(remainder) : 0)));
        }

        return checked((long)nanos);
    }

    /// <summary>Divides toward negative infinity for containing timestamp units.</summary>
    /// <param name="value">Signed count.</param>
    /// <param name="divisor">Positive unit size.</param>
    /// <returns>Floor quotient.</returns>
    private static Int128 FloorDivide(Int128 value, long divisor) => (value / divisor) - (value % divisor < 0 ? 1 : 0);

    /// <summary>Rounds timestamps to milliseconds, with midpoint ties away from the epoch.</summary>
    /// <param name="ticks">Signed ticks from the epoch.</param>
    /// <returns>Rounded milliseconds.</returns>
    private static long RoundMilliseconds(long ticks)
    {
        var quotient = Math.DivRem(ticks, TimeSpan.TicksPerMillisecond, out var remainder);
        return Math.Abs(remainder) >= HalfMillisecondTicks ? quotient + Math.Sign(remainder) : quotient;
    }

    /// <summary>Reads signed ticks from the epoch or from midnight for a time.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Elapsed ticks.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    private static long Ticks(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue).Ticks - DateTime.UnixEpoch.Ticks,
        DateTime timestamp => timestamp.Ticks - DateTime.UnixEpoch.Ticks,
        TimeOnly time => time.Ticks,
        _ => throw new FormatException("Epoch conversion requires a temporal value."),
    };

    /// <summary>Creates a timestamp from milliseconds or fractional seconds.</summary>
    /// <param name="value">Numeric input.</param>
    /// <param name="milliseconds">Interpret input as integral milliseconds.</param>
    /// <returns>Unzoned timestamp in UTC.</returns>
    /// <exception cref="FormatException">Invalid or out-of-range input.</exception>
    private static DateTime Timestamp(object value, bool milliseconds)
    {
        try
        {
            var ticks = milliseconds ? MillisecondTicks(value) : SecondTicks(value);
            return DateTime.SpecifyKind(DateTime.UnixEpoch.AddTicks(ticks), DateTimeKind.Unspecified);
        }
        catch (Exception error) when (error is ArgumentOutOfRangeException or OverflowException)
        {
            throw new FormatException("Invalid epoch timestamp value.", error);
        }
    }

    /// <summary>Converts integral milliseconds to ticks.</summary>
    /// <param name="value">Integer milliseconds.</param>
    /// <returns>Signed ticks.</returns>
    private static long MillisecondTicks(object value)
    {
        var number = value is Int128 wide ? checked((long)wide) : Convert.ToInt64(value, CultureInfo.InvariantCulture);
        return checked(number * TimeSpan.TicksPerMillisecond);
    }

    /// <summary>Converts numeric seconds to microsecond-precision ticks.</summary>
    /// <param name="value">Numeric seconds.</param>
    /// <returns>Signed ticks.</returns>
    /// <exception cref="FormatException">Input is not numeric or finite.</exception>
    private static long SecondTicks(object value)
    {
        var seconds = value switch
        {
            Int128 wide => (double)wide,
            float or double or decimal => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            _ when Integer(value) => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            _ => throw new FormatException("Timestamp conversion requires numeric seconds."),
        };
        if (!double.IsFinite(seconds))
        {
            throw new FormatException("Timestamp seconds must be finite.");
        }

        var micros = checked((long)Math.Round(seconds * TimeSpan.MicrosecondsPerSecond, MidpointRounding.ToEven));
        return checked(micros * TimeSpan.TicksPerMicrosecond);
    }

    /// <summary>Recognizes integer milliseconds without rounding other values.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Whether the value is an integer.</returns>
    private static bool Integer(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or Int128;
}
