// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts Excel serial dates and times without host timezone conversion.</summary>
internal static class ExcelSerial
{
    /// <summary>Milliseconds in a day.</summary>
    private const long MillisecondsPerDay = 86_400_000;

    /// <summary>Excel's nonexistent 1900 leap day.</summary>
    private const int FictitiousDay = 60;

    /// <summary>Typed date style index.</summary>
    private const int DateStyle = 1;

    /// <summary>Typed time style index.</summary>
    private const int TimeStyle = 2;

    /// <summary>Typed timestamp style index.</summary>
    private const int TimestampStyle = 3;

    /// <summary>Typed duration style index.</summary>
    private const int DurationStyle = 4;

    /// <summary>Half of a millisecond in ticks.</summary>
    private const long HalfMillisecondTicks = TimeSpan.TicksPerMillisecond / 2;

    /// <summary>Origin of the 1900 serial calendar.</summary>
    private static readonly DateTime Epoch1900 = new(1899, 12, 31, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Origin of the 1904 serial calendar.</summary>
    private static readonly DateTime Epoch1904 = new(1904, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Earliest date accepted for typed export.</summary>
    private static readonly DateTime MinimumWriteDate = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>First real date following the fictitious leap day.</summary>
    private static readonly DateTime March1900 = new(1900, 3, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>Decodes a nonnegative serial using its temporal style and workbook calendar.</summary>
    /// <param name="value">Numeric serial.</param>
    /// <param name="kind">Temporal style classification.</param>
    /// <param name="date1904">Whether the workbook uses the 1904 date system.</param>
    /// <returns>A date, clock time, timestamp or elapsed duration.</returns>
    /// <exception cref="InvalidDataException">The serial is invalid or outside the supported range.</exception>
    internal static object Decode(decimal value, ExcelTemporalKind kind, bool date1904)
    {
        if (value < 0)
        {
            throw new InvalidDataException("Negative Excel temporal serial.");
        }

        return kind switch
        {
            ExcelTemporalKind.Date => DecodeDate(value, date1904, false),
            ExcelTemporalKind.Timestamp => DecodeDate(value, date1904, true),
            ExcelTemporalKind.Time => DecodeTime(value),
            _ => DecodeDuration(value),
        };
    }

    /// <summary>Encodes supported temporal values using the 1900 date system.</summary>
    /// <param name="value">Temporal value.</param>
    /// <returns>Style index and corresponding serial.</returns>
    /// <exception cref="ArgumentException">The value cannot be represented by the typed writer.</exception>
    internal static (int Style, decimal Value) Encode(object value) => value switch
    {
        DateOnly date => EncodeDate(date),
        TimeOnly time => EncodeTime(time),
        DateTime timestamp => EncodeTimestamp(timestamp),
        TimeSpan duration => EncodeDuration(duration),
        _ => throw new ArgumentException("Unsupported Excel temporal value.", nameof(value)),
    };

    /// <summary>Decodes a date or timestamp, rejecting the nonexistent 1900 leap day.</summary>
    /// <param name="value">Nonnegative serial.</param>
    /// <param name="date1904">Whether the workbook uses the 1904 date system.</param>
    /// <param name="timestamp">Whether to include a rounded time of day.</param>
    /// <returns>A date or unspecified-kind timestamp.</returns>
    /// <exception cref="InvalidDataException">The serial cannot be represented.</exception>
    private static object DecodeDate(decimal value, bool date1904, bool timestamp)
    {
        var days = decimal.Floor(value);
        if (!date1904 && days == FictitiousDay)
        {
            throw new InvalidDataException("Excel serial refers to the nonexistent 1900 leap day.");
        }

        var epoch = date1904 ? Epoch1904 : Epoch1900;
        var adjusted = !date1904 && days > FictitiousDay ? days - 1 : days;
        var maximumDays = (DateTime.MaxValue.Ticks - epoch.Ticks) / TimeSpan.TicksPerDay;
        if (adjusted > maximumDays)
        {
            throw new InvalidDataException("Excel date is outside the supported range.");
        }

        var ticks = epoch.Ticks + ((long)adjusted * TimeSpan.TicksPerDay);
        if (!timestamp)
        {
            return DateOnly.FromDayNumber((int)(ticks / TimeSpan.TicksPerDay));
        }

        var timeTicks = Milliseconds(value - days) * TimeSpan.TicksPerMillisecond;
        if (timeTicks > DateTime.MaxValue.Ticks - ticks)
        {
            throw new InvalidDataException("Excel timestamp is outside the supported range.");
        }

        return new DateTime(ticks + timeTicks, DateTimeKind.Unspecified);
    }

    /// <summary>Decodes a clock time without allowing a whole day or a rounded overflow.</summary>
    /// <param name="value">Nonnegative serial.</param>
    /// <returns>Clock time at millisecond precision.</returns>
    /// <exception cref="InvalidDataException">The clock serial is outside one day.</exception>
    private static TimeOnly DecodeTime(decimal value)
    {
        if (value >= 1)
        {
            throw new InvalidDataException("Excel clock time must be less than one day.");
        }

        var milliseconds = Milliseconds(value);
        return milliseconds < MillisecondsPerDay
            ? new TimeOnly(milliseconds * TimeSpan.TicksPerMillisecond)
            : throw new InvalidDataException("Excel clock time rounds beyond the end of the day.");
    }

    /// <summary>Decodes a nonnegative elapsed duration without overflowing intermediate arithmetic.</summary>
    /// <param name="value">Nonnegative serial.</param>
    /// <returns>Elapsed duration at millisecond precision.</returns>
    /// <exception cref="InvalidDataException">The duration is outside the supported range.</exception>
    private static TimeSpan DecodeDuration(decimal value)
    {
        const long maximumMilliseconds = long.MaxValue / TimeSpan.TicksPerMillisecond;
        if (value > ((decimal)maximumMilliseconds + 1) / MillisecondsPerDay)
        {
            throw new InvalidDataException("Excel duration is outside the supported range.");
        }

        var milliseconds = Milliseconds(value);
        return milliseconds <= maximumMilliseconds
            ? TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond)
            : throw new InvalidDataException("Excel duration is outside the supported range.");
    }

    /// <summary>Rounds a bounded day count to the nearest millisecond.</summary>
    /// <param name="value">Bounded nonnegative day count.</param>
    /// <returns>The rounded millisecond count.</returns>
    private static long Milliseconds(decimal value) => (long)decimal.Round(value * MillisecondsPerDay, 0, MidpointRounding.AwayFromZero);

    /// <summary>Encodes a date.</summary>
    /// <param name="date">Date to encode.</param>
    /// <returns>Date style and serial.</returns>
    /// <exception cref="ArgumentException">The date predates the writer's calendar.</exception>
    private static (int Style, decimal Value) EncodeDate(DateOnly date)
    {
        var timestamp = date.ToDateTime(TimeOnly.MinValue);
        if (timestamp < MinimumWriteDate)
        {
            throw new ArgumentException("Excel dates before 1900 are unsupported.", nameof(date));
        }

        return (DateStyle, DateSerial(timestamp.Ticks));
    }

    /// <summary>Encodes a clock time rounded to milliseconds.</summary>
    /// <param name="time">Clock time.</param>
    /// <returns>Time style and serial.</returns>
    /// <exception cref="ArgumentException">The rounded value is outside one day.</exception>
    private static (int Style, decimal Value) EncodeTime(TimeOnly time)
    {
        var ticks = RoundWriteTicks(time.Ticks, TimeSpan.TicksPerDay - 1);
        return (TimeStyle, (decimal)ticks / TimeSpan.TicksPerDay);
    }

    /// <summary>Encodes an unspecified-kind timestamp rounded to milliseconds.</summary>
    /// <param name="timestamp">Timestamp to encode.</param>
    /// <returns>Timestamp style and serial.</returns>
    /// <exception cref="ArgumentException">The kind, date or rounded value is unsupported.</exception>
    private static (int Style, decimal Value) EncodeTimestamp(DateTime timestamp)
    {
        if (timestamp.Kind != DateTimeKind.Unspecified || timestamp < MinimumWriteDate)
        {
            throw new ArgumentException("Excel timestamps require an unspecified kind and a date from 1900 onward.", nameof(timestamp));
        }

        return (TimestampStyle, DateSerial(RoundWriteTicks(timestamp.Ticks, DateTime.MaxValue.Ticks)));
    }

    /// <summary>Encodes a nonnegative elapsed duration rounded to milliseconds.</summary>
    /// <param name="duration">Duration to encode.</param>
    /// <returns>Duration style and serial.</returns>
    /// <exception cref="ArgumentException">The duration is negative or rounds out of range.</exception>
    private static (int Style, decimal Value) EncodeDuration(TimeSpan duration)
    {
        if (duration.Ticks < 0)
        {
            throw new ArgumentException("Negative Excel durations are unsupported.", nameof(duration));
        }

        return (DurationStyle, (decimal)RoundWriteTicks(duration.Ticks, long.MaxValue) / TimeSpan.TicksPerDay);
    }

    /// <summary>Rounds nonnegative ticks to milliseconds and checks the destination limit.</summary>
    /// <param name="ticks">Unrounded ticks.</param>
    /// <param name="maximum">Maximum destination tick value.</param>
    /// <returns>The rounded ticks.</returns>
    /// <exception cref="ArgumentException">Rounding exceeds the destination limit.</exception>
    private static long RoundWriteTicks(long ticks, long maximum)
    {
        var milliseconds = ticks / TimeSpan.TicksPerMillisecond;
        if (ticks % TimeSpan.TicksPerMillisecond >= HalfMillisecondTicks)
        {
            milliseconds++;
        }

        if (milliseconds > maximum / TimeSpan.TicksPerMillisecond)
        {
            throw new ArgumentException("Excel temporal value rounds outside the supported range.");
        }

        return milliseconds * TimeSpan.TicksPerMillisecond;
    }

    /// <summary>Computes a 1900-system serial for a validated timestamp.</summary>
    /// <param name="ticks">Timestamp ticks rounded to milliseconds.</param>
    /// <returns>Excel serial.</returns>
    private static decimal DateSerial(long ticks)
    {
        var relative = ticks - Epoch1900.Ticks;
        var days = relative / TimeSpan.TicksPerDay;
        if (ticks >= March1900.Ticks)
        {
            days++;
        }

        return days + ((decimal)(relative % TimeSpan.TicksPerDay) / TimeSpan.TicksPerDay);
    }
}
