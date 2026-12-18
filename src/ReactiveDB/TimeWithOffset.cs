// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A microsecond local clock with a fixed offset east of UTC.</summary>
[System.Diagnostics.DebuggerDisplay("{LocalMicroseconds} {OffsetSeconds}")]
public readonly record struct TimeWithOffset : IComparable<TimeWithOffset>, IComparable
{
    /// <summary>Microseconds per day.</summary>
    private const long MicrosPerDay = 86_400_000_000;

    /// <summary>Minimum offset.</summary>
    private const int MinimumOffset = -57_599;

    /// <summary>Maximum offset.</summary>
    private const int MaximumOffset = 57_599;

    /// <summary>Microseconds per hour.</summary>
    private const long MicrosPerHour = 3_600_000_000;

    /// <summary>Microseconds per minute.</summary>
    private const long MicrosPerMinute = 60_000_000;

    /// <summary>Microseconds per second.</summary>
    private const long MicrosPerSecond = 1_000_000;

    /// <summary>Seconds per hour.</summary>
    private const int SecondsPerHour = 3600;

    /// <summary>Seconds per minute.</summary>
    private const int SecondsPerMinute = 60;

    /// <summary>Largest second component.</summary>
    private const int MaximumSecond = 59;

    /// <summary>Largest hour offset.</summary>
    private const int MaximumHour = 15;

    /// <summary>Supported invariant clock formats.</summary>
    private static readonly string[] ClockFormats = ["HH:mm:ss", "HH:mm:ss.FFFFFF", "HH:mm"];

    /// <summary>Initializes a new instance of the <see cref="TimeWithOffset"/> struct.</summary>
    /// <param name="localMicroseconds">Microseconds since midnight, including the end of day.</param>
    /// <param name="offsetSeconds">Offset seconds east of UTC.</param>
    public TimeWithOffset(long localMicroseconds, int offsetSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(localMicroseconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localMicroseconds, MicrosPerDay);
        ArgumentOutOfRangeException.ThrowIfLessThan(offsetSeconds, MinimumOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offsetSeconds, MaximumOffset);
        LocalMicroseconds = localMicroseconds;
        OffsetSeconds = offsetSeconds;
    }

    /// <summary>Gets the version of the unsigned comparison representation.</summary>
    public static int ComparisonKeyVersion => 1;

    /// <summary>Gets the local microseconds since midnight.</summary>
    public long LocalMicroseconds { get; }

    /// <summary>Gets the offset seconds east of UTC.</summary>
    public int OffsetSeconds { get; }

    /// <summary>Gets the version one key, ordered without wrapping at midnight.</summary>
    public ulong ComparisonKey => ((ulong)(LocalMicroseconds + (((long)MaximumOffset - OffsetSeconds) * MicrosPerSecond)) << 24) | (uint)(MaximumOffset - OffsetSeconds);

    /// <summary>Parses an invariant local clock followed by a signed offset.</summary>
    /// <param name="text">The input text.</param>
    /// <returns>The parsed clock.</returns>
    /// <exception cref="FormatException">The clock is invalid.</exception>
    public static TimeWithOffset Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TryParse(text, out var value) ? value : throw new FormatException("Invalid time with offset.");
    }

    /// <summary>Attempts to parse an invariant clock and signed offset.</summary>
    /// <param name="text">The input text.</param>
    /// <param name="value">The parsed result.</param>
    /// <returns>Whether parsing succeeded.</returns>
    public static bool TryParse(string? text, out TimeWithOffset value)
    {
        value = default;
        if (text is null)
        {
            return false;
        }

        var span = text.AsSpan().Trim();
        var sign = span.IndexOfAny('+', '-');
        if (sign < 0)
        {
            return false;
        }

        var clock = span[..sign];
        var offset = span[(sign + 1)..];
        var time = default(TimeOnly);
        var endOfDay = clock.SequenceEqual("24:00:00") || clock.SequenceEqual("24:00:00.000000");
        if (!endOfDay && !TimeOnly.TryParseExact(
            clock,
            ClockFormats,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out time))
        {
            return false;
        }

        if (!TryOffset(offset, out var seconds))
        {
            return false;
        }

        value = new(endOfDay ? MicrosPerDay : time.Ticks / TimeSpan.TicksPerMicrosecond, span[sign] == '-' ? -seconds : seconds);
        return true;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int CompareTo(TimeWithOffset other) => ComparisonKey.CompareTo(other.ComparisonKey);

    /// <inheritdoc/>
    public int CompareTo(object? obj) => obj switch { null => 1, TimeWithOffset other => CompareTo(other), _ => throw new ArgumentException("Expected a time with offset.", nameof(obj)) };

    /// <inheritdoc/>
    public override string ToString()
    {
        var seconds = Math.Abs(OffsetSeconds);
        var clock = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{LocalMicroseconds / MicrosPerHour:00}:{LocalMicroseconds / MicrosPerMinute % SecondsPerMinute:00}:{LocalMicroseconds / MicrosPerSecond % SecondsPerMinute:00}");
        var fraction = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{LocalMicroseconds % MicrosPerSecond:000000}");
        var zone = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{(OffsetSeconds < 0 ? '-' : '+')}{seconds / SecondsPerHour:00}:{seconds / SecondsPerMinute % SecondsPerMinute:00}:{seconds % SecondsPerMinute:00}");
        return $"{clock}.{fraction}{zone}";
    }

    /// <summary>Parses offset components.</summary>
    /// <param name="offset">The unsigned offset.</param>
    /// <param name="seconds">The offset seconds.</param>
    /// <returns>Whether the offset is valid.</returns>
    private static bool TryOffset(ReadOnlySpan<char> offset, out int seconds)
    {
        const int componentCount = 3;
        seconds = 0;
        Span<Range> parts = stackalloc Range[componentCount + 1];
        var count = offset.Split(parts, ':');
        if (count > componentCount)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (!int.TryParse(
                offset[parts[i]],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var part) || part > (i == 0 ? MaximumHour : MaximumSecond))
            {
                return false;
            }

            seconds = (seconds * SecondsPerMinute) + part;
        }

        for (var i = count; i < componentCount; i++)
        {
            seconds *= SecondsPerMinute;
        }

        return true;
    }
}
