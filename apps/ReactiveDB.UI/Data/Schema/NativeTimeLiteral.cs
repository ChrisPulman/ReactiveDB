// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes dates, times and durations for the ReactiveDB engine.</summary>
internal static class NativeTimeLiteral
{
    /// <summary>Date type.</summary>
    private const string Date = "DATE";

    /// <summary>Time type.</summary>
    private const string Time = "TIME";

    /// <summary>Timestamp type.</summary>
    private const string Timestamp = "TIMESTAMP";

    /// <summary>Timestamp type with nine fraction digits.</summary>
    private const string Nanosecond = "TIMESTAMP_NS";

    /// <summary>Timestamp type with a time zone.</summary>
    private const string Instant = "TIMESTAMP WITH TIME ZONE";

    /// <summary>Time type with an offset.</summary>
    private const string OffsetTime = "TIME WITH TIME ZONE";

    /// <summary>Date without a time.</summary>
    private const string DatePattern = "yyyy-MM-dd";

    /// <summary>Time with the precision of the engine.</summary>
    private const string TimePattern = "HH:mm:ss.FFFFFF";

    /// <summary>Date and time with the precision of the engine.</summary>
    private const string TimestampPattern = "yyyy-MM-dd HH:mm:ss.FFFFFF";

    /// <summary>Nanoseconds in one clock tick.</summary>
    private const int NanosecondsPerTick = 100;

    /// <summary>Duration type.</summary>
    private const string Duration = "INTERVAL";

    /// <summary>Types that take a text after their name.</summary>
    private static readonly FrozenSet<string> Names =
        FrozenSet.Create(StringComparer.Ordinal, [Date, Time, Timestamp, "TIMESTAMP_S", "TIMESTAMP_MS", Nanosecond, Instant, OffsetTime, Duration]);

    /// <summary>Gets the writers by value type.</summary>
    internal static IReadOnlyList<KeyValuePair<Type, Func<object, SqlLogicalType?, string>>> Writers { get; } =
    [
        new(typeof(DateTime), static (value, type) => Write((DateTime)value, type?.BaseName)),
        new(typeof(DateOnly), static (value, type) => Write((DateOnly)value, type?.BaseName)),
        new(typeof(TimeOnly), static (value, _) => Typed(Time, Text((TimeOnly)value, TimePattern))),
        new(typeof(DateTimeOffset), static (value, type) => Write((DateTimeOffset)value, type?.BaseName)),
        new(typeof(TimeSpan), static (value, type) => Write((TimeSpan)value, type?.BaseName)),
        new(typeof(Interval), static (value, _) => Typed(Duration, value.ToString()!)),
        new(typeof(TimeWithOffset), static (value, _) => Typed(OffsetTime, value.ToString()!)),
        new(typeof(NanosecondTimestamp), static (value, _) => Write((NanosecondTimestamp)value)),
    ];

    /// <summary>Reports whether a type holds dates or times.</summary>
    /// <param name="type">Type name.</param>
    /// <returns>Whether it takes a text after its name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsTemporal(string type) => Names.Contains(type);

    /// <summary>Writes a value with its type in front.</summary>
    /// <param name="type">Type name.</param>
    /// <param name="text">Value text.</param>
    /// <returns>The SQL literal.</returns>
    internal static string Typed(string type, string text)
    {
        var name = type switch
        {
            Instant => "TIMESTAMPTZ",
            OffsetTime => "TIMETZ",
            _ => type,
        };
        return $"{name} {SqlName.Literal(text)}";
    }

    /// <summary>Writes a date with a time.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateTime value, string? type) => type switch
    {
        Date => Typed(Date, Text(value, DatePattern)),
        Instant => Typed(Instant, $"{Text(value, TimestampPattern)}+00:00"),
        Nanosecond => Typed(Nanosecond, Text(value, $"{TimestampPattern}F")),
        not null when IsTemporal(type) => Typed(type, Text(value, TimestampPattern)),
        _ => Typed(Timestamp, Text(value, TimestampPattern)),
    };

    /// <summary>Writes a date.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateOnly value, string? type) =>
        type is null or Date || !IsTemporal(type) ? Typed(Date, Text(value, DatePattern)) : Write(value.ToDateTime(TimeOnly.MinValue), type);

    /// <summary>Writes a point in time. Types without a time zone hold it in UTC.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(DateTimeOffset value, string? type) =>
        type is null or Instant || !IsTemporal(type) ? Typed(Instant, Text(value, $"{TimestampPattern}zzz")) : Write(value.UtcDateTime, type);

    /// <summary>Writes a duration.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Column type, or null.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(TimeSpan value, string? type) => type is Time
        ? Typed(Time, Text(TimeOnly.FromTimeSpan(value), TimePattern))
        : Typed(Duration, new Interval(0, value.Days, (value - TimeSpan.FromDays(value.Days)).Ticks / TimeSpan.TicksPerMicrosecond).ToString());

    /// <summary>Writes a timestamp with nine fraction digits.</summary>
    /// <param name="value">Nanoseconds since 1970.</param>
    /// <returns>The SQL literal.</returns>
    private static string Write(NanosecondTimestamp value)
    {
        var ticks = value.NanosecondsSinceUnixEpoch / NanosecondsPerTick;
        var rest = (int)(value.NanosecondsSinceUnixEpoch % NanosecondsPerTick);
        if (rest < 0)
        {
            ticks--;
            rest += NanosecondsPerTick;
        }

        var time = DateTime.UnixEpoch.AddTicks((long)ticks);
        return Typed(Nanosecond, string.Create(CultureInfo.InvariantCulture, $"{time:yyyy-MM-dd HH:mm:ss.fffffff}{rest:00}"));
    }

    /// <summary>Formats a value without regional settings.</summary>
    /// <param name="value">Value.</param>
    /// <param name="pattern">Pattern.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(IFormattable value, string pattern) => value.ToString(pattern, CultureInfo.InvariantCulture);
}
