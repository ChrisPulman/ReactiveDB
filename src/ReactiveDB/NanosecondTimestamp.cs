// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A nanosecond timestamp, representing either UTC or a naive wall clock without a timezone.</summary>
/// <param name="NanosecondsSinceUnixEpoch">Nanoseconds from midnight 1970-01-01 in the declared clock.</param>
/// <param name="IsAdjustedToUtc">Whether the value represents UTC rather than a naive wall clock.</param>
[System.Diagnostics.DebuggerDisplay("{NanosecondsSinceUnixEpoch} ns, UTC={IsAdjustedToUtc}")]
public readonly record struct NanosecondTimestamp(Int128 NanosecondsSinceUnixEpoch, bool IsAdjustedToUtc)
{
    /// <summary>Nanoseconds in a day.</summary>
    private const long NanosecondsPerDay = 86_400_000_000_000;

    /// <summary>Nanoseconds in a tick.</summary>
    private const int NanosecondsPerTick = 100;

    /// <summary>Nanoseconds in a microsecond.</summary>
    private const int NanosecondsPerMicrosecond = 1000;

    /// <summary>Julian day of the Unix epoch.</summary>
    private const int UnixEpochJulianDay = 2_440_588;

    /// <summary>Creates a UTC instant from an offset clock.</summary>
    /// <param name="value">The instant.</param>
    /// <returns>The timestamp.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static NanosecondTimestamp FromDateTimeOffset(DateTimeOffset value) => FromDateTime(value.UtcDateTime);

    /// <summary>Creates a naive wall clock without timezone interpretation.</summary>
    /// <param name="date">The date.</param>
    /// <param name="time">The time.</param>
    /// <returns>The timestamp.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static NanosecondTimestamp FromLocalDateTime(DateOnly date, TimeOnly time) => FromDateTime(date.ToDateTime(time));

    /// <summary>Creates a timestamp from epoch microseconds, throwing on overflow.</summary>
    /// <param name="microseconds">Epoch microseconds in the declared clock.</param>
    /// <param name="isAdjustedToUtc">Whether the clock is UTC.</param>
    /// <returns>The timestamp.</returns>
    public static NanosecondTimestamp FromEpochMicroseconds(Int128 microseconds, bool isAdjustedToUtc) => new(checked(microseconds * NanosecondsPerMicrosecond), isAdjustedToUtc);

    /// <summary>Creates a timestamp from a nonnegative Julian day and nanoseconds since midnight.</summary>
    /// <param name="julianDay">A nonnegative Julian day.</param>
    /// <param name="nanosecondsOfDay">Nanoseconds since midnight, less than one day.</param>
    /// <param name="isAdjustedToUtc">Whether the clock is UTC.</param>
    /// <returns>The timestamp.</returns>
    public static NanosecondTimestamp FromJulianDay(int julianDay, long nanosecondsOfDay, bool isAdjustedToUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(julianDay);
        ArgumentOutOfRangeException.ThrowIfNegative(nanosecondsOfDay);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(nanosecondsOfDay, NanosecondsPerDay);
        return new((((Int128)julianDay - UnixEpochJulianDay) * NanosecondsPerDay) + nanosecondsOfDay, isAdjustedToUtc);
    }

    /// <summary>Returns epoch microseconds, rounding down toward negative infinity.</summary>
    /// <returns>The microsecond count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Int128 ToEpochMicroseconds() => FloorDivide(NanosecondsSinceUnixEpoch, NanosecondsPerMicrosecond);

    /// <summary>Returns legacy Julian day and nanoseconds since midnight; throws for unrepresentable days.</summary>
    /// <returns>The day and time components.</returns>
    public (int JulianDay, long NanosecondsOfDay) ToJulianDay()
    {
        var days = FloorDivide(NanosecondsSinceUnixEpoch, NanosecondsPerDay);
        var julianDay = checked((int)(days + UnixEpochJulianDay));
        ArgumentOutOfRangeException.ThrowIfNegative(julianDay);
        var remainder = NanosecondsSinceUnixEpoch % NanosecondsPerDay;
        return (julianDay, (long)(remainder < 0 ? remainder + NanosecondsPerDay : remainder));
    }

    /// <summary>Tries to return an exact UTC instant.</summary>
    /// <param name="value">The instant or default.</param>
    /// <returns>Whether this is UTC and representable.</returns>
    public bool TryGetDateTimeOffset(out DateTimeOffset value)
    {
        value = default;
        if (!IsAdjustedToUtc || !TryGetDateTime(out var date))
        {
            return false;
        }

        value = new(date);
        return true;
    }

    /// <summary>Tries to return an exact naive wall clock.</summary>
    /// <param name="date">The date or default.</param>
    /// <param name="time">The time or default.</param>
    /// <returns>Whether this is naive and representable.</returns>
    public bool TryGetLocalDateTime(out DateOnly date, out TimeOnly time)
    {
        date = default;
        time = default;
        if (IsAdjustedToUtc || !TryGetDateTime(out var value))
        {
            return false;
        }

        date = DateOnly.FromDateTime(value);
        time = TimeOnly.FromDateTime(value);
        return true;
    }

    /// <summary>Preserves UTC and unspecified clocks; rejects local clocks requiring timezone interpretation.</summary>
    /// <param name="value">The input clock value.</param>
    /// <returns>The exact timestamp.</returns>
    /// <exception cref="ArgumentException">The clock is local.</exception>
    internal static NanosecondTimestamp FromDateTime(DateTime value)
    {
        if (value.Kind == DateTimeKind.Local)
        {
            throw new ArgumentException("Local clocks require an explicit timezone conversion.", nameof(value));
        }

        return new((Int128)(value.Ticks - DateTime.UnixEpoch.Ticks) * NanosecondsPerTick, value.Kind == DateTimeKind.Utc);
    }

    /// <summary>Tries to return an exact DateTime with UTC or unspecified kind.</summary>
    /// <param name="value">The exact value, or default when precision or range prevents conversion.</param>
    /// <returns>Whether conversion is lossless.</returns>
    internal bool TryGetDateTime(out DateTime value)
    {
        value = default;
        if (NanosecondsSinceUnixEpoch % NanosecondsPerTick != 0)
        {
            return false;
        }

        var ticks = (NanosecondsSinceUnixEpoch / NanosecondsPerTick) + DateTime.UnixEpoch.Ticks;
        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
        {
            return false;
        }

        value = new((long)ticks, IsAdjustedToUtc ? DateTimeKind.Utc : DateTimeKind.Unspecified);
        return true;
    }

    /// <summary>Divides toward negative infinity without negating the minimum integer.</summary>
    /// <param name="value">The dividend.</param>
    /// <param name="divisor">The positive divisor.</param>
    /// <returns>The floor quotient.</returns>
    private static Int128 FloorDivide(Int128 value, long divisor) => (value / divisor) - (value % divisor < 0 ? 1 : 0);
}
