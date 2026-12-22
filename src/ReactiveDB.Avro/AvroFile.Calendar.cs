// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts opt-in Avro calendar and time logical types.</summary>
public static partial class AvroFile
{
    /// <summary>Days before the Unix epoch in the DateOnly calendar.</summary>
    private const int CalendarEpochDay = 719_162;

    /// <summary>Ticks per microsecond in the CLR clock.</summary>
    private const long CalendarMicrosecondTicks = 10;

    /// <summary>Resolves supported calendar annotations over their required physical types.</summary>
    /// <param name="name">Logical annotation name.</param>
    /// <param name="kind">Underlying Avro physical type.</param>
    /// <returns>The logical conversion, or null for an unknown or invalid annotation.</returns>
    private static Logical? CalendarLogical(string name, string kind) => (name, kind) switch
    {
        ("date", "int") => new(static (source, token) => DecodeCalendarDate(Integer(source, token)), static value => EncodeCalendarDate(value)),
        ("time-millis", "int") => new(
            static (source, token) => DecodeCalendarTime(Integer(source, token), TimeSpan.TicksPerMillisecond),
            static value => checked((int)EncodeCalendarTime(value, TimeSpan.TicksPerMillisecond))),
        ("time-micros", "long") => new(
            static (source, token) => DecodeCalendarTime(Long(source, token), CalendarMicrosecondTicks),
            static value => EncodeCalendarTime(value, CalendarMicrosecondTicks)),
        _ => null,
    };

    /// <summary>Decodes a signed Unix day count within the DateOnly range.</summary>
    /// <param name="value">Physical signed day count.</param>
    /// <returns>The calendar date.</returns>
    /// <exception cref="InvalidDataException">The day count is outside the supported calendar.</exception>
    private static DateOnly DecodeCalendarDate(int value)
    {
        var day = (long)value + CalendarEpochDay;
        if (day < DateOnly.MinValue.DayNumber || day > DateOnly.MaxValue.DayNumber)
        {
            throw new InvalidDataException("Avro date is outside the supported calendar.");
        }

        return DateOnly.FromDayNumber((int)day);
    }

    /// <summary>Encodes an exact DateOnly value as Unix days.</summary>
    /// <param name="value">Logical calendar date.</param>
    /// <returns>The signed physical day count.</returns>
    /// <exception cref="InvalidDataException">The value is not a DateOnly.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int EncodeCalendarDate(object? value) => value is DateOnly date
        ? date.DayNumber - CalendarEpochDay
        : throw new InvalidDataException("Avro date requires a DateOnly value.");

    /// <summary>Decodes a bounded time within one day without multiplying out-of-range values.</summary>
    /// <param name="value">Physical time units since midnight.</param>
    /// <param name="unitTicks">Ticks per physical unit.</param>
    /// <returns>The exact clock time.</returns>
    /// <exception cref="InvalidDataException">The time is outside one day.</exception>
    private static TimeOnly DecodeCalendarTime(long value, long unitTicks)
    {
        if (value < 0 || value >= TimeSpan.TicksPerDay / unitTicks)
        {
            throw new InvalidDataException("Avro time must be within one day.");
        }

        return new(value * unitTicks);
    }

    /// <summary>Encodes an exact TimeOnly value without truncating fractional physical units.</summary>
    /// <param name="value">Logical clock time.</param>
    /// <param name="unitTicks">Ticks per physical unit.</param>
    /// <returns>The physical units since midnight.</returns>
    /// <exception cref="InvalidDataException">The value has an incompatible type or precision.</exception>
    private static long EncodeCalendarTime(object? value, long unitTicks)
    {
        if (value is not TimeOnly time || time.Ticks % unitTicks != 0)
        {
            throw new InvalidDataException("Avro time requires an exactly representable TimeOnly value.");
        }

        return time.Ticks / unitTicks;
    }
}
