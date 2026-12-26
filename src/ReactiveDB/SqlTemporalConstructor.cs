// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Builds calendar and clock values from scalar parts.</summary>
internal static class SqlTemporalConstructor
{
    /// <summary>Aware timestamp function name.</summary>
    private const string AwareName = "MAKE_TIMESTAMPTZ";

    /// <summary>Diagnostic used for nonintegral date and time components.</summary>
    private const string IntegralError = "Expected an integral temporal field.";

    /// <summary>Maximum component count.</summary>
    private const int ZonedParts = 7;

    /// <summary>Number of components in a timestamp.</summary>
    private const int TimestampParts = 6;

    /// <summary>Number of components in a date or time.</summary>
    private const int Three = 3;

    /// <summary>Recognizes constructor names.</summary>
    /// <param name="name">Uppercase SQL name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool Supports(string name) => SqlIntervalConstructor.Supports(name)
        || name == AwareName
        || name is "TIME_BUCKET" or "MAKE_DATE" or "MAKE_TIME" or "MAKE_TIMESTAMP" or "MAKE_TIMESTAMP_MS" or "MAKE_TIMESTAMP_NS";

    /// <summary>Validates constructor arity.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound constructor.</returns>
    /// <exception cref="FormatException">Unsupported arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "TIME_BUCKET")
        {
            return SqlTimeBucket.Bind(args);
        }

        if (SqlIntervalConstructor.Supports(name))
        {
            return SqlIntervalConstructor.Bind(name, args);
        }

        var valid = name switch
        {
            "MAKE_DATE" => args.Count is 1 or Three,
            "MAKE_TIME" => args.Count == Three,
            "MAKE_TIMESTAMP" => args.Count is 1 or TimestampParts,
            AwareName => args.Count is 1 or TimestampParts or ZonedParts,
            _ => args.Count == 1,
        };
        if (!valid)
        {
            throw new FormatException("Invalid temporal constructor arity.");
        }

        var type = name switch
        {
            "MAKE_DATE" => "DATE",
            "MAKE_TIME" => "TIME",
            AwareName => "TIMESTAMP WITH TIME ZONE",
            "MAKE_TIMESTAMP_MS" => "TIMESTAMP_MS",
            "MAKE_TIMESTAMP_NS" => "TIMESTAMP_NS",
            _ => "TIMESTAMP",
        };
        return SqlDeclaredReader<T>.Bind(row => Construct(name, args, row), type);
    }

    /// <summary>Reads all arguments once and handles SQL null propagation.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Constructed value or null.</returns>
    private static object? Construct<T>(string name, List<Func<T, object?>> args, T row)
    {
        Components buffer = default;
        var values = buffer[..args.Count];
        for (var index = 0; index < values.Length; index++)
        {
            if (args[index](row) is not { } value)
            {
                return null;
            }

            values[index] = value;
        }

        return Evaluate(name, values);
    }

    /// <summary>Builds a date, time or timestamp.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="values">Non-null operands.</param>
    /// <returns>Temporal value.</returns>
    /// <exception cref="FormatException">Invalid or out-of-range components.</exception>
    private static object? Evaluate(string name, ReadOnlySpan<object> values)
    {
        try
        {
            if (name == "MAKE_DATE")
            {
                return Date(values);
            }

            if (name == "MAKE_TIME")
            {
                return new TimeOnly(ClockTicks(values, 0));
            }

            if (values.Length >= TimestampParts)
            {
                var days = SqlGregorian.Days(Integer(values[0]), Integer(values[1]), Integer(values[2]));
                var local = ((Int128)days * SqlExtendedTemporal.NanosPerDay) + ((Int128)ClockTicks(values, Three) * SqlExtendedTemporal.NanosPerTick);
                return Timestamp(name, values, local);
            }

            return EpochTimestamp(name, values[0]);
        }
        catch (Exception error) when (error is ArgumentException or OverflowException or InvalidCastException or TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new FormatException("Invalid temporal constructor value.", error);
        }
    }

    /// <summary>Constructs a timestamp from its signed epoch count.</summary>
    /// <param name="name">Constructor name.</param>
    /// <param name="value">Integral epoch count.</param>
    /// <returns>Exact timestamp scalar.</returns>
    private static object EpochTimestamp(string name, object value)
    {
        var unit = name switch
        {
            "MAKE_TIMESTAMP_MS" => SqlTemporalUnit.Millisecond,
            "MAKE_TIMESTAMP_NS" => SqlTemporalUnit.Nanosecond,
            AwareName => SqlTemporalUnit.Instant,
            _ => SqlTemporalUnit.Microsecond,
        };
        return SqlExtendedTemporal.FromCount(Integral(value), unit);
    }

    /// <summary>Applies a zone to calendar components.</summary>
    /// <param name="name">Constructor name.</param>
    /// <param name="values">Arguments.</param>
    /// <param name="local">Local timestamp.</param>
    /// <returns>Timestamp value.</returns>
    private static object Timestamp(string name, ReadOnlySpan<object> values, Int128 local)
    {
        if (name != AwareName)
        {
            return SqlExtendedTemporal.Finite(local, SqlTemporalUnit.Microsecond);
        }

        return values.Length == ZonedParts
            ? SqlTimezone.Convert(values[TimestampParts], SqlExtendedTemporal.Finite(local, SqlTemporalUnit.Microsecond))
            : SqlExtendedTemporal.Finite(SqlSessionZone.Resolve(local), SqlTemporalUnit.Instant);
    }

    /// <summary>Builds dates from parts, a named structure or days since the epoch.</summary>
    /// <param name="values">Arguments.</param>
    /// <returns>Date or null when a struct field is null.</returns>
    /// <exception cref="FormatException">Missing structure fields.</exception>
    private static object? Date(ReadOnlySpan<object> values)
    {
        if (values.Length == Three)
        {
            return SqlExtendedTemporal.Date(SqlGregorian.Days(Integer(values[0]), Integer(values[1]), Integer(values[2])));
        }

        if (values[0] is IReadOnlyDictionary<string, object?> fields)
        {
            if (!fields.TryGetValue("year", out var year) || !fields.TryGetValue("month", out var month) || !fields.TryGetValue("day", out var day))
            {
                throw new FormatException("Date struct requires year, month and day.");
            }

            return year is null || month is null || day is null ? null : SqlExtendedTemporal.Date(SqlGregorian.Days(Integer(year), Integer(month), Integer(day)));
        }

        return SqlExtendedTemporal.Date(Integral(values[0]));
    }

    /// <summary>Builds a time using microsecond seconds precision.</summary>
    /// <param name="values">Component values.</param>
    /// <param name="offset">Hour offset.</param>
    /// <returns>Clock ticks including any rounding carry.</returns>
    /// <exception cref="FormatException">Seconds are outside their valid range.</exception>
    private static long ClockTicks(ReadOnlySpan<object> values, int offset)
    {
        const int two = 2;
        const decimal minute = 60M;
        const decimal microsecondsPerSecond = 1_000_000M;
        var micros = values[offset + two] is ExactDecimal exact
            ? ExactClockMicros(exact)
            : ClockMicros(Convert.ToDecimal(values[offset + two], CultureInfo.InvariantCulture));
        return new TimeOnly(Integer(values[offset]), Integer(values[offset + 1])).Ticks + (micros * TimeSpan.TicksPerMicrosecond);

        static long ClockMicros(decimal seconds) => seconds >= 0 && seconds < minute
            ? decimal.ToInt64(decimal.Round(seconds * microsecondsPerSecond, 0, MidpointRounding.AwayFromZero))
            : throw new FormatException("Seconds must be between zero and sixty.");
    }

    /// <summary>Rounds an exact decimal clock field without narrowing the source.</summary>
    /// <param name="value">Seconds including a fractional component.</param>
    /// <returns>Microseconds in the minute.</returns>
    /// <exception cref="FormatException">The input is outside the valid seconds range.</exception>
    private static long ExactClockMicros(ExactDecimal value)
    {
        const int secondsPerMinute = 60;
        const int microsecondScale = 6;
        if (value.Coefficient < 0 || value.Coefficient >= secondsPerMinute * SqlExactDecimal.Power(value.Scale))
        {
            throw new FormatException("Seconds must be between zero and sixty.");
        }

        return checked((long)SqlExactDecimal.Rescale(value.Coefficient, value.Scale, microsecondScale));
    }

    /// <summary>Converts an integer component.</summary>
    /// <param name="value">Numeric input.</param>
    /// <returns>Integer value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Integer(object value) => checked((int)Integral(value));

    /// <summary>Validates an integral temporal field before narrowing it.</summary>
    /// <param name="value">Numeric operand.</param>
    /// <returns>Signed integer field.</returns>
    /// <exception cref="FormatException">The input is not an integral value.</exception>
    private static long Integral(object value)
    {
        if (value is Int128 wide)
        {
            return checked((long)wide);
        }

        if (value is ExactDecimal exact)
        {
            var integer = System.Numerics.BigInteger.DivRem(exact.Coefficient, SqlExactDecimal.Power(exact.Scale), out var remainder);
            return remainder.IsZero ? checked((long)integer) : throw new FormatException(IntegralError);
        }

        if (!SqlComparison.IsNumber(value))
        {
            throw new FormatException(IntegralError);
        }

        var number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        return number == decimal.Truncate(number) ? checked((long)number) : throw new FormatException(IntegralError);
    }

    /// <summary>Inline storage for the largest constructor signature.</summary>
    [System.Runtime.CompilerServices.InlineArray(ZonedParts)]
    private struct Components
    {
        /// <summary>First component in the inline buffer.</summary>
        private object _first;
    }
}
