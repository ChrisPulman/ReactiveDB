// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Reads dates and times. ISO text is always accepted, and otherwise the culture of the person who types applies.</summary>
internal static class TimeText
{
    /// <summary>ISO date.</summary>
    internal const string DatePattern = "yyyy-MM-dd";

    /// <summary>ISO date and time with every fraction digit.</summary>
    internal const string TimestampPattern = "yyyy-MM-dd HH:mm:ss.FFFFFFF";

    /// <summary>Time of day with every fraction digit.</summary>
    internal const string TimePattern = "HH:mm:ss.FFFFFFF";

    /// <summary>Position of the character between an ISO date and time.</summary>
    private const int TimeSeparator = 10;

    /// <summary>Length of an offset without minutes, such as "+02".</summary>
    private const int ShortOffset = 3;

    /// <summary>Digit groups of a complete date.</summary>
    private const int DateParts = 3;

    /// <summary>Number of parts in a duration.</summary>
    private const int DurationParts = 3;

    /// <summary>Minutes in an hour, and seconds in a minute.</summary>
    private const int Sixty = 60;

    /// <summary>What to type for a date.</summary>
    private const string DateHelp = "Enter a date, such as 2026-01-31.";

    /// <summary>What to type for a date and time.</summary>
    private const string TimestampHelp = "Enter a date and time, such as 2026-01-31 14:30:00.";

    /// <summary>What to type for a point in time.</summary>
    private const string InstantHelp = "Enter a date and time with an offset, such as 2026-01-31 14:30:00+01:00.";

    /// <summary>What to type for a time.</summary>
    private const string TimeHelp = "Enter a time, such as 14:30:00.";

    /// <summary>ISO forms without an offset.</summary>
    private static readonly string[] Timestamps = [TimestampPattern, "yyyy-MM-dd HH:mm", DatePattern];

    /// <summary>ISO forms with an offset.</summary>
    private static readonly string[] Instants = ["yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", "yyyy-MM-dd HH:mmzzz"];

    /// <summary>ISO forms of a time.</summary>
    private static readonly string[] Times = [TimePattern, "HH:mm"];

    /// <summary>Reads a calendar date.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The value in the storage type of the column.</returns>
    internal static ParsedValue Date(string text, ColumnFormat format, CultureInfo culture)
    {
        if (!TryLocal(text, culture, out var time))
        {
            return ParsedValue.Reject(DateHelp);
        }

        if (TimeOnly.FromDateTime(time) != TimeOnly.MinValue)
        {
            return ParsedValue.Reject("This column stores no time. Enter only a date, such as 2026-01-31.");
        }

        return ParsedValue.Accept(format.Storage == typeof(DateOnly) ? DateOnly.FromDateTime(time) : Store(text, time, DatePattern, format));
    }

    /// <summary>Reads a date and time without a time zone.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The value in the storage type of the column.</returns>
    internal static ParsedValue Timestamp(string text, ColumnFormat format, CultureInfo culture)
    {
        if (TryLocal(text, culture, out var time))
        {
            return ParsedValue.Accept(Store(text, time, TimestampPattern, format));
        }

        return ParsedValue.Reject(TryInstant(text, out _) ? "This column stores no time zone. Remove the offset." : TimestampHelp);
    }

    /// <summary>Reads a point in time. Text without an offset is in UTC, because that is how such values are shown.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The value in the storage type of the column.</returns>
    internal static ParsedValue Instant(string text, ColumnFormat format, CultureInfo culture)
    {
        DateTimeOffset instant;
        if (TryLocal(text, culture, out var time))
        {
            instant = new(time, TimeSpan.Zero);
        }
        else if (!TryInstant(text, out instant))
        {
            return ParsedValue.Reject(InstantHelp);
        }

        return format.Storage == typeof(DateTime) ? ParsedValue.Accept(instant.UtcDateTime) : ParsedValue.Accept(instant);
    }

    /// <summary>Reads a time of day or a duration.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The value in the storage type of the column.</returns>
    internal static ParsedValue Time(string text, ColumnFormat format, CultureInfo culture)
    {
        var trimmed = text.Trim();
        var isDay = TimeOnly.TryParseExact(trimmed, Times, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            || TimeOnly.TryParse(trimmed, culture, out time);
        if (format.Storage != typeof(TimeSpan))
        {
            return isDay
                ? ParsedValue.Accept(format.Storage == typeof(TimeOnly) ? time : time.ToString(TimePattern, CultureInfo.InvariantCulture))
                : ParsedValue.Reject(TimeHelp);
        }

        var duration = isDay ? time.ToTimeSpan() : ParseDuration(trimmed);
        return duration is { } value && (int)value.TotalHours >= (int)format.Minimum && (int)value.TotalHours <= (int)format.Maximum
            ? ParsedValue.Accept(value)
            : ParsedValue.Reject(TimeHelp);
    }

    /// <summary>Formats a duration, which can be negative or longer than a day.</summary>
    /// <param name="value">Duration.</param>
    /// <returns>Hours, minutes, seconds and an optional fraction.</returns>
    internal static string Duration(TimeSpan value)
    {
        var size = value.Duration();
        var sign = value < TimeSpan.Zero ? "-" : string.Empty;
        var rest = TimeOnly.FromTimeSpan(new(size.Ticks % TimeSpan.TicksPerHour)).ToString("mm:ss.FFFFFFF", CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"{sign}{(int)size.TotalHours:00}:{rest}");
    }

    /// <summary>Selects the stored form of a date.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="time">Its value.</param>
    /// <param name="pattern">Form for text columns.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>A date, or text that keeps the ISO form that was typed.</returns>
    private static object Store(string text, DateTime time, string pattern, ColumnFormat format)
    {
        if (format.Storage != typeof(string))
        {
            return time;
        }

        return IsIso(text.Trim(), out _) ? text.Trim() : time.ToString(pattern, CultureInfo.InvariantCulture);
    }

    /// <summary>Reads a date with an optional time and without an offset.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <param name="time">Local value.</param>
    /// <returns>Whether the text is complete.</returns>
    private static bool TryLocal(string text, CultureInfo culture, out DateTime time)
    {
        var trimmed = text.Trim();
        return IsIso(trimmed, out time)
            || (IsComplete(trimmed)
                && !TryInstant(trimmed, out _)
                && DateTime.TryParse(trimmed, culture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out time)
                && time.Year > 1);
    }

    /// <summary>Reads an ISO date with an optional time.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="time">Local value.</param>
    /// <returns>Whether the text has the ISO form.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsIso(string text, out DateTime time) =>
        DateTime.TryParseExact(Spaced(text), Timestamps, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>Reads an ISO date and time with an offset.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="instant">Point in time.</param>
    /// <returns>Whether the text has an offset.</returns>
    private static bool TryInstant(string text, out DateTimeOffset instant)
    {
        var spaced = Spaced(text.Trim());
        if (spaced.EndsWith('Z') || spaced.EndsWith('z'))
        {
            spaced = $"{spaced[..^1]}+00:00";
        }
        else if (spaced.Length > TimeSeparator + ShortOffset && spaced[^ShortOffset] is '+' or '-')
        {
            spaced = $"{spaced}:00";
        }

        return DateTimeOffset.TryParseExact(spaced, Instants, CultureInfo.InvariantCulture, DateTimeStyles.AllowInnerWhite, out instant);
    }

    /// <summary>Replaces the letter between an ISO date and time with a space.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <returns>The text in one form.</returns>
    private static string Spaced(string text) =>
        text.Length > TimeSeparator && text[TimeSeparator] is 'T' or 't' ? $"{text[..TimeSeparator]} {text[(TimeSeparator + 1)..]}" : text;

    /// <summary>Requires a day, a month and a year, because a missing part would be guessed.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <returns>Whether the text has a month name or three groups of digits.</returns>
    private static bool IsComplete(string text)
    {
        var groups = 0;
        var inside = false;
        foreach (var character in text)
        {
            if (char.IsLetter(character))
            {
                return true;
            }

            var digit = char.IsAsciiDigit(character);
            groups += digit && !inside ? 1 : 0;
            inside = digit;
        }

        return groups >= DateParts;
    }

    /// <summary>Reads hours, minutes and optional seconds, where hours can exceed a day.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <returns>The duration, or null when the text has another form.</returns>
    private static TimeSpan? ParseDuration(string text)
    {
        var parts = text.TrimStart('-').Split(':');
        if (parts.Length is not (DurationParts - 1 or DurationParts))
        {
            return null;
        }

        var hours = Part(parts[0], int.MaxValue);
        var minutes = Part(parts[1], Sixty);
        var seconds = parts.Length == DurationParts ? Part(parts[^1], Sixty) : decimal.Zero;
        if (hours is null || minutes is null || seconds is null || hours != decimal.Truncate(hours.Value) || minutes != decimal.Truncate(minutes.Value))
        {
            return null;
        }

        var duration = new TimeSpan((int)hours, (int)minutes, 0) + new TimeSpan((long)(seconds.Value * TimeSpan.TicksPerSecond));
        return text.StartsWith('-') ? -duration : duration;
    }

    /// <summary>Reads one part of a duration.</summary>
    /// <param name="text">Digits with an optional fraction.</param>
    /// <param name="limit">First value that is too large.</param>
    /// <returns>The number, or null when it is not valid.</returns>
    private static decimal? Part(string text, int limit) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number < limit ? number : null;
}
