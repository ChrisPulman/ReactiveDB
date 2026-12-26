// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Converts ISO calendar and clock values without using the host time zone.</summary>
internal static class SqlTemporal
{
    /// <summary>ISO calendar format.</summary>
    private const string Calendar = "yyyy-MM-dd";

    /// <summary>Clock format with optional microseconds.</summary>
    private const string Clock = "HH:mm:ss.FFFFFF";

    /// <summary>Unzoned date and time format.</summary>
    private const string Combined = $"{Calendar} {Clock}";

    /// <summary>Accepted clock inputs.</summary>
    private static readonly string[] Times = [Clock, "HH:mm"];

    /// <summary>Extracts a calendar date.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Calendar date or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object? Date(object value) => SqlTemporalParse.Convert(value, SqlTemporalUnit.Date);

    /// <summary>Extracts a time of day.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Time of day or null.</returns>
    internal static object? Time(object value) => SqlSessionZone.Civil(value) switch
    {
        SqlEndOfDay boundary => boundary,
        TimeOnly time => MicroClock(time.Ticks),
        TimeWithOffset clock => clock.LocalMicroseconds == TimeSpan.MicrosecondsPerDay ? default(SqlEndOfDay) : new TimeOnly(clock.LocalMicroseconds * TimeSpan.TicksPerMicrosecond),
        string text when text.Trim() == "24:00:00" => default(SqlEndOfDay),
        DateTime instant => MicroClock(TimeOnly.FromDateTime(instant).Ticks),
        DateTimeOffset instant => MicroClock(TimeOnly.FromDateTime(instant.UtcDateTime).Ticks),
        (SqlExtendedTemporal { Unit: not SqlTemporalUnit.Date, IsInfinite: false } or NanosecondTimestamp) and var clock => ExtendedClock(clock),
        string text when TimeOnly.TryParseExact(text.Trim(), Times, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) => parsed,
        _ => null,
    };

    /// <summary>Reads an unzoned timestamp or promotes a date to midnight.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Timestamp or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object? Timestamp(object value) => SqlTemporalParse.Convert(value, SqlTemporalUnit.Microsecond);

    /// <summary>Formats dates, times and timestamps in invariant SQL notation, showing instants in the session time zone.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Formatted text.</returns>
    internal static string? Format(object value) => SqlSessionZone.For(value) is { } zone ? zone.Format(value) : Canonical(value);

    /// <summary>Formats values for storage, where instants always use UTC.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Formatted text.</returns>
    internal static string? Canonical(object value) => value switch
    {
        SqlEnumValue item => item.Label,
        SqlEndOfDay boundary => boundary.ToString(),
        TimeWithOffset clock => clock.ToString(),
        DateOnly date => date.ToString(Calendar, CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString(Clock, CultureInfo.InvariantCulture),
        DateTime instant => instant.ToString(Combined, CultureInfo.InvariantCulture),
        DateTimeOffset instant => instant.ToUniversalTime().ToString($"{Combined}zzz", CultureInfo.InvariantCulture),
        SqlExtendedTemporal temporal => temporal.ToString(),
        NanosecondTimestamp { NanosecondsSinceUnixEpoch: var nanos } temporal when nanos > long.MinValue && nanos < long.MaxValue =>
            new SqlExtendedTemporal((long)nanos, SqlTemporalUnit.Nanosecond) + (temporal.IsAdjustedToUtc ? "+00:00" : string.Empty),
        _ => SqlMath.Text(value),
    };

    /// <summary>Reads the time of day without narrowing the epoch count.</summary>
    /// <param name="value">Finite timestamp.</param>
    /// <returns>Microsecond clock value.</returns>
    private static TimeOnly ExtendedClock(object value)
    {
        var nanos = SqlExtendedTemporal.EpochNanoseconds(value);
        var clock = nanos - (SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay) * SqlExtendedTemporal.NanosPerDay);
        return new((long)(clock / SqlExtendedTemporal.NanosPerMicrosecond) * TimeSpan.TicksPerMicrosecond);
    }

    /// <summary>Normalizes an existing CLR clock to the SQL microsecond precision.</summary>
    /// <param name="ticks">Ticks since midnight.</param>
    /// <returns>Microsecond clock value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TimeOnly MicroClock(long ticks) => new(ticks - (ticks % TimeSpan.TicksPerMicrosecond));
}
