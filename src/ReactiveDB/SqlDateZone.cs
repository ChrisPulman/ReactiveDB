// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Extracts timezone fields before invariant calendar parsing.</summary>
internal static class SqlDateZone
{
    /// <summary>Portable names for common timezone abbreviations.</summary>
    private static readonly FrozenDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PST"] = "America/Los_Angeles", ["PDT"] = "America/Los_Angeles",
        ["EST"] = "America/New_York", ["EDT"] = "America/New_York",
        ["CST"] = "America/Chicago", ["CDT"] = "America/Chicago",
        ["MST"] = "America/Denver", ["MDT"] = "America/Denver",
        ["GMT"] = "UTC", ["Z"] = "UTC",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Converts supported scalars to UTC instants without consulting the host timezone.</summary>
    /// <param name="value">Non-null scalar.</param>
    /// <returns>Absolute instant or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object? Convert(object value) => SqlTemporalParse.Convert(value, SqlTemporalUnit.Instant);

    /// <summary>Validates format-list elements and identifies timezone result promotion.</summary>
    /// <param name="formats">Ordered format list.</param>
    /// <returns>Whether any format contains a timezone.</returns>
    /// <exception cref="FormatException">An element is not text.</exception>
    internal static bool Aware(IList formats)
    {
        var aware = false;
        for (var index = 0; index < formats.Count; index++)
        {
            if (formats[index] is not string format)
            {
                throw new FormatException("Format list elements must be text.");
            }

            aware |= Directive(format) >= 0;
        }

        return aware;
    }

    /// <summary>Finds an unescaped timezone directive.</summary>
    /// <param name="format">SQL layout.</param>
    /// <returns>Percent position, or minus one.</returns>
    /// <exception cref="FormatException">Repeated timezone directive.</exception>
    internal static int Directive(string format)
    {
        var found = -1;
        for (var index = 0; index < format.Length - 1; index++)
        {
            if (format[index] != '%')
            {
                continue;
            }

            var position = index++;
            if (format[index] is not ('z' or 'Z'))
            {
                continue;
            }

            if (found >= 0)
            {
                throw new FormatException("Only one timezone directive is permitted.");
            }

            found = position;
        }

        return found;
    }

    /// <summary>Creates a cached cursor for a validated SQL timezone layout.</summary>
    /// <param name="format">Validated SQL layout.</param>
    /// <returns>Timezone cursor, or null for ordinary layouts.</returns>
    internal static SqlDateZoneSelection? Selection(string format)
    {
        var position = Directive(format);
        return position < 0 ? null : new(format, position);
    }

    /// <summary>Validates a bounded zone candidate before choosing an ambiguous suffix boundary.</summary>
    /// <param name="token">Candidate system timezone identifier.</param>
    /// <returns>Whether the name resolves.</returns>
    internal static bool Known(ReadOnlySpan<char> token) => Zone(token) is not null;

    /// <summary>Resolves a parsed wall clock to a UTC instant.</summary>
    /// <param name="token">Timezone field in the original input.</param>
    /// <param name="numeric">Whether a numeric offset is required.</param>
    /// <param name="local">Parsed wall clock.</param>
    /// <returns>UTC instant or null.</returns>
    internal static object? Instant(ReadOnlySpan<char> token, bool numeric, object? local)
    {
        var wall = local switch
        {
            DateTime calendar => SqlExtendedTemporal.EpochNanoseconds(calendar),
            NanosecondTimestamp exact => exact.NanosecondsSinceUnixEpoch,
            Int128 extended => extended,
            _ => (Int128?)null,
        };
        if (wall is null || !Offset(token, numeric, wall.Value, out var offset))
        {
            return null;
        }

        var adjusted = wall.Value - offset;
        if (local is NanosecondTimestamp)
        {
            return adjusted <= long.MinValue || adjusted >= long.MaxValue ? null : new NanosecondTimestamp(adjusted, true);
        }

        return Finish(adjusted, local is DateTime);
    }

    /// <summary>Checks the adjusted finite range before constructing an instant.</summary>
    /// <param name="adjusted">UTC epoch nanoseconds.</param>
    /// <param name="calendar">Whether the original parser supplied a CLR calendar.</param>
    /// <returns>UTC instant or null outside the finite timestamp range.</returns>
    private static object? Finish(Int128 adjusted, bool calendar)
    {
        if (calendar)
        {
            var ticks = SqlExtendedTemporal.FloorDivide(adjusted, SqlExtendedTemporal.NanosPerTick) + DateTime.UnixEpoch.Ticks;
            if (ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
            {
                return new DateTimeOffset((long)ticks, TimeSpan.Zero);
            }
        }

        var count = SqlExtendedTemporal.FloorDivide(adjusted, SqlExtendedTemporal.NanosPerMicrosecond);
        return count <= long.MinValue || count >= long.MaxValue
            ? null
            : SqlExtendedTemporal.FromCount((long)count, SqlTemporalUnit.Instant);
    }

    /// <summary>Validates an offset or named timezone for a local epoch value.</summary>
    /// <param name="token">Timezone field.</param>
    /// <param name="numeric">Whether an explicit numeric offset is required.</param>
    /// <param name="local">Wall clock epoch nanoseconds.</param>
    /// <param name="offset">Resolved UTC offset in nanoseconds.</param>
    /// <returns>Whether recognized and outside a skipped local interval.</returns>
    private static bool Offset(ReadOnlySpan<char> token, bool numeric, Int128 local, out long offset)
    {
        offset = default;
        if (numeric)
        {
            if (!NumericOffset(token, out var parsed))
            {
                return false;
            }

            offset = parsed.Ticks * SqlExtendedTemporal.NanosPerTick;
            return true;
        }

        if (Zone(token) is not { } zone)
        {
            return false;
        }

        offset = zone.LocalOffset(local, out var gap);
        return !gap;
    }

    /// <summary>Resolves portable aliases and IANA zone identifiers.</summary>
    /// <param name="token">Timezone token.</param>
    /// <returns>Zone, or null when unknown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlZoneRules? Zone(ReadOnlySpan<char> token) =>
        Aliases.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out var alias) ? SqlZoneRules.Find(alias) : SqlZoneRules.FindToken(token);

    /// <summary>Validates a signed numeric UTC offset.</summary>
    /// <param name="token">Offset text.</param>
    /// <param name="offset">Parsed offset.</param>
    /// <returns>Whether recognized.</returns>
    private static bool NumericOffset(ReadOnlySpan<char> token, out TimeSpan offset)
    {
        const int hoursPerDay = 24;
        const int minutesPerHour = 60;
        const int hourWidth = 2;
        const int shortWidth = 3;
        offset = default;
        var hours = int.Parse(token.Slice(1, hourWidth), CultureInfo.InvariantCulture);
        var minutes = token.Length == shortWidth ? 0 : int.Parse(token.Slice(token.Length - hourWidth), CultureInfo.InvariantCulture);
        if (hours >= hoursPerDay || minutes >= minutesPerHour)
        {
            return false;
        }

        offset = TimeSpan.FromMinutes(((hours * minutesPerHour) + minutes) * (token[0] == '-' ? -1 : 1));
        return true;
    }
}
