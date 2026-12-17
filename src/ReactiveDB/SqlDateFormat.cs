// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Formats SQL dates and timestamps without consulting the machine culture or time zone.</summary>
internal static class SqlDateFormat
{
    /// <summary>Invariant date and time patterns indexed by SQL format code.</summary>
    private static readonly FrozenDictionary<char, string> Patterns = new Dictionary<char, string>
    {
        ['a'] = "ddd",
        ['A'] = "dddd",
        ['b'] = "MMM",
        ['h'] = "MMM",
        ['B'] = "MMMM",
        ['d'] = "dd",
        ['m'] = "MM",
        ['y'] = "yy",
        ['Y'] = "yyyy",
        ['H'] = "HH",
        ['I'] = "hh",
        ['p'] = "tt",
        ['M'] = "mm",
        ['S'] = "ss",
        ['g'] = "fff",
        ['f'] = "ffffff",
        ['n'] = "fffffff'00'",
        ['x'] = "yyyy-MM-dd",
        ['T'] = "HH:mm:ss",
        ['X'] = "HH:mm:ss",
        ['c'] = "yyyy-MM-dd HH:mm:ss",
        ['%'] = "'%'",
        ['z'] = "'+00'",
        ['Z'] = "''",
    }.ToFrozenDictionary();

    /// <summary>Equivalent ISO layouts handled by one invariant formatting pass.</summary>
    private static readonly FrozenDictionary<string, string> Layouts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["%Y-%m-%d %H:%M:%S"] = Patterns['c'],
        ["%c"] = Patterns['c'],
        ["%Y-%m-%d"] = Patterns['x'],
        ["%x"] = Patterns['x'],
        ["%H:%M:%S"] = Patterns['T'],
        ["%T"] = Patterns['T'],
        ["%X"] = Patterns['X'],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Formats which permit omitting leading zeroes.</summary>
    private static readonly FrozenDictionary<char, string> Unpadded = new Dictionary<char, string>
    { ['d'] = "%d", ['m'] = "%M", ['y'] = "%y", ['H'] = "%H", ['I'] = "%h", ['M'] = "%m", ['S'] = "%s" }.ToFrozenDictionary();

    /// <summary>Reads both argument orders, preserving null input.</summary>
    /// <param name="left">Value or format.</param>
    /// <param name="right">Format or value.</param>
    /// <returns>Formatted text or SQL null.</returns>
    /// <exception cref="FormatException">Invalid argument types.</exception>
    internal static string? Format(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        if (left is string)
        {
            (left, right) = (right, left);
        }

        var date = left switch
        {
            DateOnly day => day.ToDateTime(TimeOnly.MinValue),
            DateTime timestamp => timestamp,
            _ => throw new FormatException("Expected a DATE or TIMESTAMP."),
        };
        return FormatDate(date, right as string ?? throw new FormatException("Expected a format string."));
    }

    /// <summary>Formats common ISO layouts in a single pass.</summary>
    /// <param name="date">Temporal value.</param>
    /// <param name="format">Requested layout.</param>
    /// <returns>Invariant text.</returns>
    private static string FormatDate(DateTime date, string format) =>
        Layouts.TryGetValue(format, out var pattern) ? date.ToString(pattern, CultureInfo.InvariantCulture) : Render(date, format);

    /// <summary>Copies literal spans and writes fields into a stack buffer that grows for long output.</summary>
    /// <param name="date">Temporal value.</param>
    /// <param name="format">Format string.</param>
    /// <returns>Formatted result.</returns>
    /// <exception cref="FormatException">Incomplete field.</exception>
    private static string Render(DateTime date, ReadOnlySpan<char> format)
    {
        const int capacity = 128;
        var output = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture, stackalloc char[capacity]);
        int position;
        while ((position = format.IndexOf('%')) >= 0)
        {
            output.AppendFormatted(format[..position]);
            format = format[(position + 1)..];
            var plain = format.StartsWith('-');
            if (plain)
            {
                format = format[1..];
            }

            if (format.IsEmpty)
            {
                throw new FormatException("Incomplete date format code.");
            }

            var code = format[0];
            if ((plain ? Unpadded : Patterns).TryGetValue(code, out var pattern))
            {
                output.AppendFormatted(date, pattern);
            }
            else
            {
                Calendar(ref output, date, code, plain);
            }

            format = format[1..];
        }

        output.AppendFormatted(format);
        return output.ToStringAndClear();
    }

    /// <summary>Writes ordinal fields and week numbers.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="date">Temporal input.</param>
    /// <param name="code">Field identifier.</param>
    /// <param name="plain">Whether to suppress padding.</param>
    /// <exception cref="FormatException">Invalid field or modifier.</exception>
    private static void Calendar(ref DefaultInterpolatedStringHandler output, DateTime date, char code, bool plain)
    {
        if (code == 'j')
        {
            output.AppendFormatted(date.DayOfYear, plain ? "D" : "D3");
            return;
        }

        if (plain)
        {
            throw new FormatException("Invalid unpadded date format code.");
        }

        const int daysPerWeek = 7;
        var weekday = (int)date.DayOfWeek;
        var monday = (weekday + (daysPerWeek - 1)) % daysPerWeek;
        var (number, pattern) = code switch
        {
            'w' => (weekday, "D"),
            'u' => (monday + 1, "D"),
            'G' => (ISOWeek.GetYear(date), "D4"),
            'V' => (ISOWeek.GetWeekOfYear(date), "D2"),
            'U' => ((date.DayOfYear + daysPerWeek - 1 - weekday) / daysPerWeek, "D2"),
            'W' => ((date.DayOfYear + daysPerWeek - 1 - monday) / daysPerWeek, "D2"),
            _ => throw new FormatException("Unknown date format code."),
        };
        output.AppendFormatted(number, pattern);
    }
}
