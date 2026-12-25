// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using NpgsqlTypes;

namespace ReactiveDB.UI.Data;

/// <summary>Formats durations and timestamps that have no readable text of their own.</summary>
internal static class CellTime
{
    /// <summary>Sortable date and time with up to seven fractional digits.</summary>
    internal const string Moment = "yyyy-MM-dd HH:mm:ss.FFFFFFF";

    /// <summary>Sortable date.</summary>
    internal const string Day = "yyyy-MM-dd";

    /// <summary>Months in a year.</summary>
    private const int MonthsPerYear = 12;

    /// <summary>Seconds in a minute and minutes in an hour.</summary>
    private const int Sixty = 60;

    /// <summary>Seconds in an hour.</summary>
    private const int SecondsPerHour = 3600;

    /// <summary>Nanoseconds in a second.</summary>
    private const int NanosecondsPerSecond = 1_000_000_000;

    /// <summary>Digits needed for nanoseconds.</summary>
    private const int NanosecondDigits = 9;

    /// <summary>Digits needed for ticks.</summary>
    private const int TickDigits = 7;

    /// <summary>Julian day before the first day of the calendar.</summary>
    private const int JulianOffset = 1_721_426;

    /// <summary>First second of ORC timestamps.</summary>
    private static readonly DateTime OrcEpoch = new(2015, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Formats a calendar interval, for example <c>1 month 2 days 01:30:00</c>.</summary>
    /// <param name="value">Interval.</param>
    /// <returns>Readable text that databases accept.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(Interval value) => Text(value.Months, value.Days, (Int128)value.Microseconds * TimeSpan.TicksPerMicrosecond);

    /// <summary>Formats a PostgreSQL interval.</summary>
    /// <param name="value">Interval.</param>
    /// <returns>Readable text that databases accept.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(NpgsqlInterval value) => Text(value.Months, value.Days, (Int128)value.Time * TimeSpan.TicksPerMicrosecond);

    /// <summary>Formats an Avro duration.</summary>
    /// <param name="value">Duration.</param>
    /// <returns>Readable text that databases accept.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(AvroDuration value) => Text(value.Months, value.Days, value.Milliseconds * TimeSpan.TicksPerMillisecond);

    /// <summary>Formats a duration or time of day.</summary>
    /// <param name="value">Duration.</param>
    /// <returns>Readable text that databases accept.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(TimeSpan value) => Text(0, value.Days, value.Ticks % TimeSpan.TicksPerDay);

    /// <summary>Formats a time with an offset, omitting empty parts.</summary>
    /// <param name="value">Time.</param>
    /// <returns>Sortable text.</returns>
    internal static string Text(TimeWithOffset value)
    {
        var offset = Math.Abs(value.OffsetSeconds);
        var seconds = offset % Sixty;
        var zone = string.Create(CultureInfo.InvariantCulture, $"{(value.OffsetSeconds < 0 ? '-' : '+')}{offset / SecondsPerHour:00}:{offset / Sixty % Sixty:00}");
        return $"{Clock((Int128)value.LocalMicroseconds * TimeSpan.TicksPerMicrosecond)}{zone}{(seconds == 0 ? string.Empty : seconds.ToString("':'00", CultureInfo.InvariantCulture))}";
    }

    /// <summary>Formats a timestamp with nanoseconds.</summary>
    /// <param name="value">Timestamp.</param>
    /// <returns>Sortable text, or the count of nanoseconds outside the calendar.</returns>
    internal static string Text(NanosecondTimestamp value)
    {
        if (value.NanosecondsSinceUnixEpoch < long.MinValue || value.NanosecondsSinceUnixEpoch > long.MaxValue)
        {
            return $"{value.NanosecondsSinceUnixEpoch.ToString(CultureInfo.InvariantCulture)} ns";
        }

        var (day, nanoseconds) = value.ToJulianDay();
        var date = DateOnly.FromDayNumber(day - JulianOffset).ToString(Day, CultureInfo.InvariantCulture);
        var time = Clock(nanoseconds / NanosecondsPerSecond, (int)(nanoseconds % NanosecondsPerSecond), NanosecondDigits);
        return $"{date} {time}{(value.IsAdjustedToUtc ? "+00:00" : string.Empty)}";
    }

    /// <summary>Formats an ORC timestamp.</summary>
    /// <param name="value">Timestamp.</param>
    /// <returns>Sortable text, or the count of seconds outside the calendar.</returns>
    internal static string Text(OrcTimestamp value)
    {
        var limit = (DateTime.MaxValue - OrcEpoch).TotalSeconds - 1;
        if (Math.Abs((double)value.SecondsSince2015) > limit || OrcEpoch.Ticks + ((Int128)value.SecondsSince2015 * TimeSpan.TicksPerSecond) < 0)
        {
            return $"{value.SecondsSince2015.ToString(CultureInfo.InvariantCulture)} s";
        }

        var time = OrcEpoch.AddTicks(value.SecondsSince2015 * TimeSpan.TicksPerSecond);
        return $"{time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}{Fraction(value.Nanoseconds, NanosecondDigits)}{(value.IsInstant ? "+00:00" : string.Empty)}";
    }

    /// <summary>Joins the parts of an interval that are not empty.</summary>
    /// <param name="months">Whole months.</param>
    /// <param name="days">Whole days.</param>
    /// <param name="ticks">Remaining time.</param>
    /// <returns>Readable text.</returns>
    private static string Text(long months, long days, Int128 ticks)
    {
        var parts = new List<string>();
        Add(months / MonthsPerYear, "year");
        Add(months % MonthsPerYear, "month");
        Add(days, "day");
        if (ticks != 0 || parts.Count == 0)
        {
            parts.Add(Clock(ticks));
        }

        return string.Join(' ', parts);

        void Add(long count, string unit)
        {
            if (count != 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(Math.Abs(count) == 1 ? string.Empty : "s")}"));
            }
        }
    }

    /// <summary>Formats a signed clock value.</summary>
    /// <param name="ticks">Time.</param>
    /// <returns>Hours, minutes and seconds with a fraction when it is not zero.</returns>
    private static string Clock(Int128 ticks)
    {
        var length = Int128.Abs(ticks);
        var clock = Clock((long)(length / TimeSpan.TicksPerSecond), (int)(length % TimeSpan.TicksPerSecond), TickDigits);
        return ticks < 0 ? $"-{clock}" : clock;
    }

    /// <summary>Formats hours, minutes and seconds.</summary>
    /// <param name="seconds">Whole seconds.</param>
    /// <param name="fraction">Remaining units.</param>
    /// <param name="digits">Digits of the fraction.</param>
    /// <returns>Clock text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Clock(long seconds, int fraction, int digits) =>
        string.Create(CultureInfo.InvariantCulture, $"{seconds / SecondsPerHour:00}:{seconds / Sixty % Sixty:00}:{seconds % Sixty:00}{Fraction(fraction, digits)}");

    /// <summary>Formats a fraction of a second without trailing zeros.</summary>
    /// <param name="value">Units after the point.</param>
    /// <param name="digits">Digits of the unit.</param>
    /// <returns>The fraction with its point, or an empty string.</returns>
    private static string Fraction(int value, int digits) =>
        value == 0 ? string.Empty : $".{value.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0').TrimEnd('0')}";
}
