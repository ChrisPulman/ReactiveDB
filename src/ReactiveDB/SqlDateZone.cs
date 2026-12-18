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
    internal static object? Convert(object value) => value switch
    {
        DateTimeOffset instant => instant.ToUniversalTime(),
        DateTime timestamp => new DateTimeOffset(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)),
        DateOnly date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
        string text when DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed) => parsed,
        _ => null,
    };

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
    internal static bool Known(ReadOnlySpan<char> token) => Zone(token.ToString()) is not null;

    /// <summary>Parses a timezone token and resolves the absolute UTC instant.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="format">SQL layout.</param>
    /// <param name="position">Timezone directive position.</param>
    /// <param name="selection">Cached complete-layout selector.</param>
    /// <param name="read">Calendar reader with timezone replaced by a literal.</param>
    /// <returns>UTC instant or null.</returns>
    internal static DateTimeOffset? Parse(string text, string format, int position, SqlDateZoneSelection selection, Func<string, string, DateTime?> read)
    {
        const int directiveLength = 2;
        var token = selection.Find(text);
        if (token is null)
        {
            return null;
        }

        var numeric = format[position + 1] == 'z';
        var layout = string.Concat(format.AsSpan(0, position), "!", format.AsSpan(position + directiveLength));
        return Instant(text, layout, token.Value.Start, token.Value.Length, numeric, read);
    }

    /// <summary>Attempts one token boundary while preserving surrounding literal text.</summary>
    /// <param name="text">Input timestamp.</param>
    /// <param name="layout">Layout with a placeholder.</param>
    /// <param name="position">Token start.</param>
    /// <param name="length">Token length.</param>
    /// <param name="numeric">Whether the token is an offset.</param>
    /// <param name="read">Calendar parser.</param>
    /// <returns>Validated instant or null.</returns>
    private static DateTimeOffset? Instant(string text, string layout, int position, int length, bool numeric, Func<string, string, DateTime?> read)
    {
        var local = read(string.Concat(text.AsSpan(0, position), "!", text.AsSpan(position + length)), layout);
        if (local is null || !Offset(text[position..(position + length)], numeric, local.Value, out var offset))
        {
            return null;
        }

        var ticks = local.Value.Ticks - offset.Ticks;
        return ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks
            ? null
            : new DateTimeOffset(new DateTime(ticks, DateTimeKind.Utc));
    }

    /// <summary>Validates an offset or named timezone for a local calendar value.</summary>
    /// <param name="token">Timezone field.</param>
    /// <param name="numeric">Whether an explicit numeric offset is required.</param>
    /// <param name="local">Wall clock timestamp.</param>
    /// <param name="offset">Resolved UTC offset.</param>
    /// <returns>Whether recognized.</returns>
    private static bool Offset(string token, bool numeric, DateTime local, out TimeSpan offset)
    {
        if (numeric)
        {
            return NumericOffset(token, out offset);
        }

        var zone = Zone(token);
        offset = default;
        if (zone is null || zone.IsInvalidTime(local))
        {
            return false;
        }

        offset = zone.GetUtcOffset(local);
        return true;
    }

    /// <summary>Resolves portable aliases and system timezone identifiers.</summary>
    /// <param name="token">Timezone token.</param>
    /// <returns>System timezone, or null when unknown.</returns>
    private static TimeZoneInfo? Zone(string token) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(Aliases.GetValueOrDefault(token, token), out var zone) ? zone : null;

    /// <summary>Validates a signed numeric UTC offset.</summary>
    /// <param name="token">Offset text.</param>
    /// <param name="offset">Parsed offset.</param>
    /// <returns>Whether recognized.</returns>
    private static bool NumericOffset(string token, out TimeSpan offset)
    {
        const int hoursPerDay = 24;
        const int minutesPerHour = 60;
        const int hourWidth = 2;
        const int shortWidth = 3;
        offset = default;
        var hours = int.Parse(token.AsSpan(1, hourWidth), CultureInfo.InvariantCulture);
        var minutes = token.Length == shortWidth ? 0 : int.Parse(token.AsSpan(token.Length - hourWidth), CultureInfo.InvariantCulture);
        if (hours >= hoursPerDay || minutes >= minutesPerHour)
        {
            return false;
        }

        offset = TimeSpan.FromMinutes(((hours * minutesPerHour) + minutes) * (token[0] == '-' ? -1 : 1));
        return true;
    }
}
