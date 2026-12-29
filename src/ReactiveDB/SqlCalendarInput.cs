// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Resolves week and ordinal fields while the invariant parser reads ordinary fields.</summary>
internal record struct SqlCalendarInput
{
    /// <summary>Number of days in a week.</summary>
    private const int Week = 7;

    /// <summary>Largest accepted week number.</summary>
    private const int LastWeek = 53;

    /// <summary>Widths of fields that differ from the default two digits.</summary>
    private static readonly FrozenDictionary<char, int> Widths = new Dictionary<char, int>
    { ['Y'] = 4, ['T'] = 8, ['X'] = 8, ['x'] = 10, ['c'] = 19, ['g'] = 3, ['f'] = 6, ['n'] = 7, ['%'] = 1 }.ToFrozenDictionary();

    /// <summary>Week or ordinal convention.</summary>
    private char _unit;

    /// <summary>One-based ordinal or week number.</summary>
    private int _number;

    /// <summary>ISO week-year, when explicit.</summary>
    private int _isoYear;

    /// <summary>Monday-based ISO weekday.</summary>
    private int _isoDay;

    /// <summary>Sunday-based calendar weekday.</summary>
    private int? _weekday;

    /// <summary>Whether a Gregorian year was specified.</summary>
    private bool _year;

    /// <summary>Whether a month or day takes priority over offset fields.</summary>
    private bool _explicit;

    /// <summary>Recognizes calendar directives that need separate arithmetic.</summary>
    /// <param name="code">Field code.</param>
    /// <param name="plain">Unpadded modifier.</param>
    /// <returns>Whether to consume an offset.</returns>
    internal static bool IsOffset(char code, bool plain) => code == 'j' || (!plain && IsWeek(code));

    /// <summary>Extracts numeric offsets and parses all other fields using the original culture.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="format">SQL format.</param>
    /// <param name="pattern">Translated format.</param>
    /// <param name="culture">Invariant parsing culture.</param>
    /// <returns>Resolved timestamp or null.</returns>
    internal static DateTime? Parse(string text, string format, string pattern, CultureInfo culture)
    {
        const int inlineLength = 128;
        char[]? rented = null;
        Span<char> buffer = text.Length <= inlineLength ? stackalloc char[inlineLength] : (rented = ArrayPool<char>.Shared.Rent(text.Length));
        try
        {
            SqlCalendarInput fields = default;
            var length = fields.Copy(text, format, buffer);
            return length >= 0 && DateTime.TryParseExact(buffer[..length], pattern, culture, DateTimeStyles.NoCurrentDateDefault, out var value)
                ? fields.Resolve(value)
                : null;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented, true);
            }
        }
    }

    /// <summary>Recognizes ISO and calendar week directives.</summary>
    /// <param name="code">Field code.</param>
    /// <returns>Whether the field is a week field.</returns>
    private static bool IsWeek(char code) => code is 'G' or 'V' or 'u' or 'w' or 'U' or 'W';

    /// <summary>Reads up to the requested number of digits.</summary>
    /// <param name="input">Remaining text.</param>
    /// <param name="width">Maximum field width.</param>
    /// <returns>Integer or minus one if absent.</returns>
    private static int Digits(ref ReadOnlySpan<char> input, int width)
    {
        const int radix = 10;
        var value = 0;
        var index = 0;
        while (index < width && index < input.Length && char.IsAsciiDigit(input[index]))
        {
            value = (value * radix) + (input[index] - '0');
            index++;
        }

        input = input[index..];
        return index == 0 ? -1 : value;
    }

    /// <summary>Finds the end of one ordinary date or clock field.</summary>
    /// <param name="code">Field code.</param>
    /// <param name="text">Remaining input.</param>
    /// <param name="plain">Unpadded field.</param>
    /// <returns>Width in characters.</returns>
    private static int Width(char code, ReadOnlySpan<char> text, bool plain)
    {
        const int pair = 2;
        if (plain)
        {
            return text.Length >= pair && char.IsAsciiDigit(text[1]) ? pair : 1;
        }

        if ("aAbBh".Contains(code, StringComparison.Ordinal))
        {
            var count = 0;
            while (count < text.Length && char.IsAsciiLetter(text[count]))
            {
                count++;
            }

            return count;
        }

        return Widths.GetValueOrDefault(code, pair);
    }

    /// <summary>Restores the clock component if the result fits the supported year range.</summary>
    /// <param name="number">Zero-based day.</param>
    /// <param name="value">Parsed time.</param>
    /// <returns>Combined timestamp or null.</returns>
    private static DateTime? Combine(int number, DateTime value) =>
        (uint)number <= (uint)DateOnly.MaxValue.DayNumber ? DateOnly.FromDayNumber(number).ToDateTime(TimeOnly.FromDateTime(value)) : null;

    /// <summary>Substitutes a marker for each offset while retaining ordinary input.</summary>
    /// <param name="input">Text including any default year suffix.</param>
    /// <param name="format">SQL layout.</param>
    /// <param name="buffer">Destination.</param>
    /// <returns>Written length or minus one.</returns>
    private int Copy(ReadOnlySpan<char> input, string format, Span<char> buffer)
    {
        var written = 0;
        for (var i = 0; i < format.Length; i++)
        {
            var width = 1;
            if (format[i] == '%')
            {
                i++;
                var plain = format[i] == '-';
                i += plain ? 1 : 0;
                var code = format[i];
                if (IsOffset(code, plain))
                {
                    if (!Offset(code, ref input))
                    {
                        return -1;
                    }

                    buffer[written] = '!';
                    written++;
                    continue;
                }

                width = Ordinary(code, input, plain);
            }

            if (width > input.Length)
            {
                return -1;
            }

            input[..width].CopyTo(buffer[written..]);
            input = input[width..];
            written += width;
        }

        input.CopyTo(buffer[written..]);
        return written + input.Length;
    }

    /// <summary>Records ordinary calendar inputs and finds their width.</summary>
    /// <param name="code">Field code.</param>
    /// <param name="input">Remaining text.</param>
    /// <param name="plain">Whether unpadded.</param>
    /// <returns>Field width.</returns>
    private int Ordinary(char code, ReadOnlySpan<char> input, bool plain)
    {
        _explicit |= code is 'm' or 'd' or 'b' or 'B' or 'h' or 'x' or 'c';
        _year |= code is 'y' or 'Y';
        return Width(code, input, plain);
    }

    /// <summary>Reads a numeric field and checks its domain.</summary>
    /// <param name="code">Offset code.</param>
    /// <param name="input">Remaining source.</param>
    /// <returns>Whether the field was accepted.</returns>
    private bool Offset(char code, ref ReadOnlySpan<char> input)
    {
        const int yearWidth = 4;
        const int lastSundayIndex = 6;
        switch (code)
        {
            case 'G':
            {
                if (_isoYear != 0)
                {
                    return false;
                }

                _isoYear = Digits(ref input, yearWidth);
                return _isoYear > 0;
            }

            case 'u':
            {
                if (_isoDay != 0)
                {
                    return false;
                }

                _isoDay = Digits(ref input, 1);
                return _isoDay is >= 1 and <= Week;
            }

            case 'w':
            {
                _weekday = Digits(ref input, 1);
                return _weekday is >= 0 and <= lastSundayIndex;
            }

            default:
                return Number(code, ref input);
        }
    }

    /// <summary>Reads one mutually exclusive ordinal or week number.</summary>
    /// <param name="code">Offset convention.</param>
    /// <param name="input">Remaining text.</param>
    /// <returns>Whether the value was valid.</returns>
    private bool Number(char code, ref ReadOnlySpan<char> input)
    {
        const int ordinalWidth = 3;
        const int weekWidth = 2;
        if (_unit != default)
        {
            return false;
        }

        _unit = code;
        _number = Digits(ref input, code == 'j' ? ordinalWidth : weekWidth);
        return code switch
        {
            'j' => _number > 0,
            'V' => _number is >= 1 and <= LastWeek,
            _ => _number is >= 0 and <= LastWeek,
        };
    }

    /// <summary>Combines the date boundary with the parsed clock.</summary>
    /// <param name="value">Parsed ordinary fields.</param>
    /// <returns>Timestamp within the supported range.</returns>
    private readonly DateTime? Resolve(DateTime value)
    {
        if (_explicit)
        {
            return value;
        }

        if (_unit == 'V' || _isoYear != 0)
        {
            return Iso(value);
        }

        var start = DateOnly.FromDateTime(value);
        if (_unit == 'j')
        {
            const int december = 12;
            const int last = 31;
            return _number <= new DateOnly(value.Year, december, last).DayOfYear
                ? value.AddDays(_number - 1)
                : null;
        }

        if (_unit == default)
        {
            return value;
        }

        var monday = _unit == 'W' ? 1 : 0;
        var first = (monday - (int)start.DayOfWeek + Week) % Week;
        var day = ((_weekday ?? monday) - monday + Week) % Week;
        return Combine(start.DayNumber + first + ((_number - 1) * Week) + day, value);
    }

    /// <summary>Converts an ISO week-year, week and day into a Gregorian timestamp.</summary>
    /// <param name="value">Parsed clock.</param>
    /// <returns>Timestamp or null.</returns>
    private readonly DateTime? Iso(DateTime value)
    {
        const int defaultYear = 1900;
        const int fourth = 4;
        if (_year || _unit is not (default(char) or 'V'))
        {
            return null;
        }

        var year = _isoYear == 0 ? defaultYear : _isoYear;
        if (_number > ISOWeek.GetWeeksInYear(year))
        {
            return null;
        }

        var anchor = new DateOnly(year, 1, fourth);
        var first = anchor.DayNumber - (((int)anchor.DayOfWeek + Week - 1) % Week);
        var offset = ((Math.Max(_number, 1) - 1) * Week) + Math.Max(_isoDay, 1) - 1;
        return Combine(first + offset, value);
    }
}
