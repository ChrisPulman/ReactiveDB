// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses complete invariant ISO temporal tokens without converting through CLR ticks.</summary>
internal static class SqlTemporalParse
{
    /// <summary>Width of a two-digit ISO field.</summary>
    private const int Pair = 2;

    /// <summary>Width of a separator followed by one ISO field.</summary>
    private const int Segment = Pair + 1;

    /// <summary>Number of seconds or minutes within a larger clock unit.</summary>
    private const int Sexagesimal = 60;

    /// <summary>Number of hours in a civil day.</summary>
    private const int Hours = 24;

    /// <summary>Converts a complete scalar without swallowing non-conversion failures.</summary>
    /// <param name="value">Input scalar.</param>
    /// <param name="unit">Target unit.</param>
    /// <returns>Converted value or null.</returns>
    internal static object? Convert(object value, SqlTemporalUnit unit)
    {
        try
        {
            return value switch
            {
                string text when !text.Contains('\0', StringComparison.Ordinal) => Parse(text.AsSpan().Trim(), unit),
                SqlExtendedTemporal { IsInfinite: true } time => new SqlExtendedTemporal(time.Count, unit),
                _ when SqlExtendedTemporal.IsCalendar(value) => SqlExtendedTemporal.Finite(SqlSessionZone.Project(value, unit), unit),
                _ => null,
            };
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Parses an ISO date or timestamp using its logical unit.</summary>
    /// <param name="text">Complete input.</param>
    /// <param name="unit">Target unit.</param>
    /// <returns>Converted value or null.</returns>
    private static object? Parse(ReadOnlySpan<char> text, SqlTemporalUnit unit)
    {
        if (text.Equals("infinity", StringComparison.OrdinalIgnoreCase) || text.Equals("+infinity", StringComparison.OrdinalIgnoreCase))
        {
            return new SqlExtendedTemporal(long.MaxValue, unit);
        }

        if (text.Equals("-infinity", StringComparison.OrdinalIgnoreCase))
        {
            return new SqlExtendedTemporal(long.MinValue, unit);
        }

        text = StripEra(text, out var bc);
        var separator = text.IndexOfAny(' ', 'T');
        var calendar = separator < 0 ? text : text[..separator];
        var days = Calendar(calendar, bc);
        if (unit == SqlTemporalUnit.Date)
        {
            return separator < 0 ? SqlExtendedTemporal.Date(days) : null;
        }

        var nanos = (Int128)days * SqlExtendedTemporal.NanosPerDay;
        var zoned = false;
        if (separator >= 0)
        {
            nanos += ClockWithOffset(text[(separator + 1)..], unit, out zoned);
        }

        return SqlExtendedTemporal.Finite(zoned || unit != SqlTemporalUnit.Instant ? nanos : SqlSessionZone.Resolve(nanos), unit);
    }

    /// <summary>Removes an optional ISO-era label in bare or parenthesized form.</summary>
    /// <param name="text">Complete input.</param>
    /// <param name="bc">Whether the input used a BC label.</param>
    /// <returns>Input without the era suffix.</returns>
    private static ReadOnlySpan<char> StripEra(ReadOnlySpan<char> text, out bool bc)
    {
        const int parenthesized = Segment + Pair;
        if (text.EndsWith(" (BC)", StringComparison.OrdinalIgnoreCase))
        {
            bc = true;
            return text[..^parenthesized];
        }

        bc = text.EndsWith(" BC", StringComparison.OrdinalIgnoreCase);
        return bc || text.EndsWith(" AD", StringComparison.OrdinalIgnoreCase) ? text[..^Segment] : text;
    }

    /// <summary>Determines the exact clock offset from midnight on the target timeline.</summary>
    /// <param name="clock">Clock and optional numeric UTC offset.</param>
    /// <param name="unit">Logical target.</param>
    /// <param name="zoned">Whether the text supplied an offset.</param>
    /// <returns>Nanoseconds from civil midnight.</returns>
    /// <exception cref="FormatException">An offset was supplied for an unzoned value.</exception>
    private static long ClockWithOffset(ReadOnlySpan<char> clock, SqlTemporalUnit unit, out bool zoned)
    {
        var suffix = clock.IndexOfAny('+', '-', 'Z');
        zoned = suffix >= 0;
        if (!zoned)
        {
            return Clock(clock);
        }

        return unit == SqlTemporalUnit.Instant
            ? Clock(clock[..suffix].TrimEnd()) - (OffsetSeconds(clock[suffix..]) * SqlExtendedTemporal.NanosPerSecond)
            : throw new FormatException("An unzoned timestamp cannot include a UTC offset.");
    }

    /// <summary>Parses a complete Gregorian ISO date.</summary>
    /// <param name="text">Calendar fields.</param>
    /// <param name="bc">Whether to interpret the year as a BC label.</param>
    /// <returns>Signed epoch days.</returns>
    /// <exception cref="FormatException">The calendar token is invalid.</exception>
    private static long Calendar(ReadOnlySpan<char> text, bool bc)
    {
        const long maximumYearMagnitude = 300_000_000_000;
        const int minimumDateWidth = 10;
        const int monthStart = (Segment * 2) - 1;
        const int yearEnd = Segment * 2;
        if (text.Length < minimumDateWidth || text[^yearEnd] != '-' || text[^Segment] != '-'
            || !long.TryParse(text[..^yearEnd], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var year)
            || year is < -maximumYearMagnitude or > maximumYearMagnitude || (bc && year <= 0))
        {
            throw new FormatException("Invalid ISO date.");
        }

        return SqlGregorian.Days(bc ? 1 - year : year, Digits(text[^monthStart..^Segment]), Digits(text[^Pair..]));
    }

    /// <summary>Parses clock fields and optional exact fractional seconds.</summary>
    /// <param name="text">Complete clock text.</param>
    /// <returns>Nanoseconds since midnight.</returns>
    /// <exception cref="FormatException">A clock field is invalid.</exception>
    private static long Clock(ReadOnlySpan<char> text)
    {
        const int minuteWidth = Pair + Segment;
        const int secondWidth = minuteWidth + Segment;
        const int secondStart = minuteWidth + 1;
        if (!ClockShape(text, minuteWidth, secondWidth))
        {
            throw new FormatException("Invalid ISO clock.");
        }

        var hour = Digits(text[..Pair]);
        var minute = Digits(text.Slice(Segment, Pair));
        var second = text.Length == minuteWidth ? 0 : Digits(text.Slice(secondStart, Pair));
        if (hour >= Hours || minute >= Sexagesimal || second >= Sexagesimal)
        {
            throw new FormatException("Invalid ISO clock fields.");
        }

        var whole = (hour * SqlExtendedTemporal.NanosPerHour) + (minute * SqlExtendedTemporal.NanosPerMinute) + (second * SqlExtendedTemporal.NanosPerSecond);
        return text.Length <= secondWidth ? whole : whole + Fraction(text[secondWidth..]);
    }

    /// <summary>Checks fixed clock separators before slicing the numeric fields.</summary>
    /// <param name="text">Clock text.</param>
    /// <param name="minutes">Length through the minutes field.</param>
    /// <param name="seconds">Length through the seconds field.</param>
    /// <returns>Whether the layout is valid.</returns>
    private static bool ClockShape(ReadOnlySpan<char> text, int minutes, int seconds) =>
        text.Length >= minutes && text[Pair] == ':' && (text.Length == minutes || (text.Length >= seconds && text[minutes] == ':'));

    /// <summary>Reads up to nine fractional digits with no intermediate rounding.</summary>
    /// <param name="text">Decimal point and fraction.</param>
    /// <returns>Fractional nanoseconds.</returns>
    /// <exception cref="FormatException">The fraction is not a valid decimal fraction.</exception>
    private static int Fraction(ReadOnlySpan<char> text)
    {
        const int precision = 9;
        const int radix = 10;
        var fraction = text[1..];
        if (text[0] != '.' || fraction.Length is < 1 or > precision)
        {
            throw new FormatException("Invalid timestamp fraction.");
        }

        var nanos = Digits(fraction);
        for (var index = fraction.Length; index < precision; index++)
        {
            nanos *= radix;
        }

        return nanos;
    }

    /// <summary>Parses Z or a signed ISO numeric offset.</summary>
    /// <param name="text">Complete offset text.</param>
    /// <returns>Signed offset seconds.</returns>
    /// <exception cref="FormatException">The numeric offset is invalid.</exception>
    private static int OffsetSeconds(ReadOnlySpan<char> text)
    {
        if (text.SequenceEqual("Z"))
        {
            return 0;
        }

        const int compactWidth = Segment + Pair;
        const int colonWidth = compactWidth + 1;
        const int secondsWidth = colonWidth + Segment;
        var seconds = 0;
        if (text.Length == secondsWidth && text[colonWidth] == ':')
        {
            seconds = Digits(text[(colonWidth + 1)..]);
            text = text[..colonWidth];
        }

        var minutes = text.Length switch
        {
            Segment => 0,
            compactWidth => Digits(text[Segment..]),
            colonWidth when text[Segment] == ':' => Digits(text[(Segment + 1)..]),
            _ => throw new FormatException("Invalid numeric UTC offset."),
        };
        var hours = Digits(text.Slice(1, Pair));
        if (hours >= Hours || minutes >= Sexagesimal || seconds >= Sexagesimal)
        {
            throw new FormatException("Invalid numeric UTC offset fields.");
        }

        return ((((hours * Sexagesimal) + minutes) * Sexagesimal) + seconds) * (text[0] == '-' ? -1 : 1);
    }

    /// <summary>Reads a fixed-width sequence of decimal digits.</summary>
    /// <param name="text">Digits without sign or spaces.</param>
    /// <returns>Parsed field.</returns>
    /// <exception cref="FormatException">The field contains non-digits.</exception>
    private static int Digits(ReadOnlySpan<char> text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException("Invalid ISO numeric field.");
}
