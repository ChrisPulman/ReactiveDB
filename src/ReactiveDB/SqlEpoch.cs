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

    /// <summary>Declaration returned by integral epoch readers.</summary>
    private const string BigInt = "BIGINT";

    /// <summary>Nanoseconds in one tick.</summary>
    private const int NanosPerTick = 100;

    /// <summary>Microseconds in one millisecond.</summary>
    private const int MicrosPerMillisecond = 1000;

    /// <summary>Nanoseconds in one microsecond.</summary>
    private const int NanosPerMicrosecond = 1000;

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
        return SqlDeclaredReader<T>.Bind(row => read(row) is { } value ? Evaluate(name, value) : null, name switch
        {
            "TO_TIMESTAMP" => "TIMESTAMP WITH TIME ZONE",
            EpochName => "DOUBLE",
            MillisecondsName => MillisecondDeclaration(SqlCastReader<T>.TypeOf(read.Target)),
            _ => BigInt,
        });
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
        const int unixJulianDay = 2_440_588;
        return unixJulianDay + ((double)SqlExtendedTemporal.EpochNanoseconds(value) / SqlExtendedTemporal.NanosPerDay);
    }

    /// <summary>Returns fractional seconds for a temporal value.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Elapsed seconds.</returns>
    internal static object Seconds(object value) => value is Interval interval
        ? SqlIntervalFields.Reader(EpochName)(interval)
        : (double)TemporalNanos(value) / SqlExtendedTemporal.NanosPerSecond;

    /// <summary>Retains the result type of a statically typed millisecond overload.</summary>
    /// <param name="argument">Bound argument type, if known.</param>
    /// <returns>Result declaration or null if the argument type is not known.</returns>
    private static string? MillisecondDeclaration(string? argument)
    {
        var type = argument?.ToUpperInvariant();
        return IntegerDeclaration(type) ? "TIMESTAMP_MS" : EpochDeclaration(type);
    }

    /// <summary>Identifies SQL integers accepted by the timestamp constructor overload.</summary>
    /// <param name="type">Normalized declaration.</param>
    /// <returns>Whether the argument is integral.</returns>
    private static bool IntegerDeclaration(string? type) =>
        type is "TINYINT" or "SMALLINT" or "INTEGER" or BigInt or "HUGEINT" or "UTINYINT" or "USMALLINT" or "UINTEGER" or "UBIGINT";

    /// <summary>Returns the epoch count type for declared dates, clocks, timestamps and intervals.</summary>
    /// <param name="type">Normalized declaration.</param>
    /// <returns>Result type when known.</returns>
    private static string? EpochDeclaration(string? type) =>
        type is "DATE" or "TIME" or "TIMESTAMP" or "TIMESTAMP_S" or "TIMESTAMP_MS" or "TIMESTAMP_NS" or "TIMESTAMPTZ" or "TIMESTAMP WITH TIME ZONE" or "INTERVAL"
            ? BigInt
            : null;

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
    private static long Units(string name, object value) => value is Interval interval
        ? name switch
        {
            MillisecondsName => checked((long)(((interval.Magnitude - interval.Microseconds) / MicrosPerMillisecond) + (interval.Microseconds / MicrosPerMillisecond))),
            "EPOCH_US" => checked((long)interval.Magnitude),
            _ => checked((long)(interval.Magnitude * NanosPerMicrosecond)),
        }
        : NanosecondUnits(name, TemporalNanos(value), SqlExtendedTemporal.IsCalendar(value));

    /// <summary>Converts exact nanoseconds without a tick intermediate.</summary>
    /// <param name="name">Requested unit.</param>
    /// <param name="nanos">Exact nanosecond count.</param>
    /// <param name="calendar">Whether to apply calendar precision rules.</param>
    /// <returns>Checked integral epoch count.</returns>
    private static long NanosecondUnits(string name, Int128 nanos, bool calendar)
    {
        if (name == "EPOCH_US")
        {
            return checked((long)SqlExtendedTemporal.FloorDivide(nanos, NanosPerMicrosecond));
        }

        if (name == MillisecondsName)
        {
            const int nanosPerMillisecond = 1_000_000;
            const int halfMillisecond = 500_000;
            var quotient = nanos / nanosPerMillisecond;
            var remainder = nanos % nanosPerMillisecond;
            return checked((long)(quotient + (calendar && Int128.Abs(remainder) >= halfMillisecond ? Int128.Sign(remainder) : 0)));
        }

        return checked((long)nanos);
    }

    /// <summary>Reads signed nanoseconds from the epoch or from midnight for a time.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Elapsed nanoseconds.</returns>
    private static Int128 TemporalNanos(object value) => value switch
    {
        TimeOnly time => (Int128)time.Ticks * NanosPerTick,
        SqlEndOfDay => SqlExtendedTemporal.NanosPerDay,
        _ => SqlExtendedTemporal.EpochNanoseconds(value),
    };

    /// <summary>Creates a timestamp from milliseconds or fractional seconds.</summary>
    /// <param name="value">Numeric input.</param>
    /// <param name="milliseconds">Interpret input as integral milliseconds.</param>
    /// <returns>Unzoned milliseconds or absolute microseconds.</returns>
    /// <exception cref="FormatException">Invalid or out-of-range input.</exception>
    private static object Timestamp(object value, bool milliseconds)
    {
        try
        {
            return milliseconds
                ? SqlExtendedTemporal.FromCount(value is Int128 wide ? checked((long)wide) : Convert.ToInt64(value, CultureInfo.InvariantCulture), SqlTemporalUnit.Millisecond)
                : SqlExtendedTemporal.FromCount(SecondMicroseconds(value), SqlTemporalUnit.Instant);
        }
        catch (Exception error) when (error is ArgumentOutOfRangeException or OverflowException)
        {
            throw new FormatException("Invalid epoch timestamp value.", error);
        }
    }

    /// <summary>Converts numeric seconds to microseconds.</summary>
    /// <param name="value">Numeric seconds.</param>
    /// <returns>Signed microseconds.</returns>
    /// <exception cref="FormatException">Input is not numeric or finite.</exception>
    private static long SecondMicroseconds(object value)
    {
        const int microsecondScale = 6;
        if (value is SqlExactDecimal wideDecimal)
        {
            return checked((long)SqlExactDecimal.Rescale(wideDecimal.Coefficient, wideDecimal.Scale, microsecondScale, MidpointRounding.ToEven));
        }

        if (value is decimal exact)
        {
            return checked((long)decimal.Round(exact * TimeSpan.MicrosecondsPerSecond, MidpointRounding.ToEven));
        }

        if (Integer(value))
        {
            var integer = value is Int128 wide ? wide : (Int128)Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            return checked((long)checked(integer * TimeSpan.MicrosecondsPerSecond));
        }

        var seconds = value switch
        {
            float or double => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            _ => throw new FormatException("Timestamp conversion requires numeric seconds."),
        };
        if (!double.IsFinite(seconds))
        {
            throw new FormatException("Timestamp seconds must be finite.");
        }

        return checked((long)Math.Round(seconds * TimeSpan.MicrosecondsPerSecond, MidpointRounding.ToEven));
    }

    /// <summary>Recognizes integer milliseconds without rounding other values.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Whether the value is an integer.</returns>
    private static bool Integer(object value) => value is byte or sbyte or short or ushort or int or uint or long or ulong or Int128;
}
