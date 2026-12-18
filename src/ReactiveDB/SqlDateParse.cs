// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Parses invariant SQL date layouts without runtime code generation.</summary>
internal sealed class SqlDateParse
{
    /// <summary>Supported format vocabulary.</summary>
    private static readonly FrozenDictionary<char, string> Codes = new Dictionary<char, string>
    {
        ['a'] = "ddd", ['A'] = "dddd", ['b'] = "MMM", ['h'] = "MMM", ['B'] = "MMMM",
        ['d'] = "dd", ['m'] = "MM", ['y'] = "yy", ['Y'] = "yyyy", ['H'] = "HH", ['I'] = "hh",
        ['p'] = "tt", ['M'] = "mm", ['S'] = "ss", ['g'] = "fff", ['f'] = "ffffff", ['n'] = "fffffff",
        ['x'] = "yyyy-MM-dd", ['T'] = "HH:mm:ss", ['X'] = "HH:mm:ss", ['c'] = "yyyy-MM-dd HH:mm:ss",
        ['%'] = "\\%", ['z'] = "\\!", ['Z'] = "\\!",
    }.ToFrozenDictionary();

    /// <summary>Invariant two-digit years pivot at 69.</summary>
    private static readonly CultureInfo ParseCulture = Culture();

    /// <summary>Latest immutable layout for this bound expression.</summary>
    private Layout? _last;

    /// <summary>Previous immutable layout for alternating formats.</summary>
    private Layout? _previous;

    /// <summary>Binds one parser with a two-entry format cache.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">SQL function.</param>
    /// <param name="args">Text and formats.</param>
    /// <returns>Reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("STRPTIME" or "TRY_STRPTIME"))
        {
            return null;
        }

        var tolerant = name == "TRY_STRPTIME";
        if (args.Count != 2)
        {
            throw new FormatException("STRPTIME requires two arguments.");
        }

        var parser = new SqlDateParse();
        string? declaration = null;
        if (args[1].Target is SqlLiteralReader<T> { Value: string format })
        {
            declaration = SqlDateZone.Directive(format) >= 0 ? "TIMESTAMPTZ" : "TIMESTAMP";
        }
        else if (args[1].Target is SqlDeclaredReader<T> { Constant: IList formats })
        {
            declaration = SqlDateZone.Aware(formats) ? "TIMESTAMPTZ" : "TIMESTAMP";
        }

        return SqlDeclaredReader<T>.Bind(row => parser.Parse(args[0](row), args[1](row), tolerant), declaration);
    }

    /// <summary>Translates supported codes while escaping literal text.</summary>
    /// <param name="format">SQL layout.</param>
    /// <param name="year">Whether a year is specified.</param>
    /// <param name="nanos">Whether trailing nanoseconds occur.</param>
    /// <param name="calendar">Whether week or ordinal fields require normalization.</param>
    /// <returns>Invariant .NET layout.</returns>
    /// <exception cref="FormatException">Unsupported or incomplete code.</exception>
    private static string Pattern(string format, out bool year, out bool nanos, out bool calendar)
    {
        calendar = false;
        year = false;
        nanos = false;
        var output = new StringBuilder(format.Length);
        for (var i = 0; i < format.Length; i++)
        {
            var character = format[i];
            if (character != '%')
            {
                _ = output.Append('\\').Append(character);
                continue;
            }

            var code = Code(format, ref i, out var plain);
            if (SqlCalendarInput.IsOffset(code, plain))
            {
                calendar = true;
                year |= code == 'G';
                _ = output.Append("\\!");
                continue;
            }

            if (code == 'n')
            {
                if (i != format.Length - 1)
                {
                    throw new FormatException("Nanosecond fields must be last.");
                }

                nanos = true;
            }

            year |= "Yyxc".Contains(code, StringComparison.Ordinal);
            if (!Codes.TryGetValue(code, out var pattern))
            {
                throw new FormatException("Unsupported date format code.");
            }

            _ = output.Append(plain ? Unpadded(code) : pattern);
        }

        return output.ToString();
    }

    /// <summary>Reads a complete format code and optional padding modifier.</summary>
    /// <param name="format">Layout.</param>
    /// <param name="position">Percent position.</param>
    /// <param name="plain">Unpadded field.</param>
    /// <returns>Code.</returns>
    /// <exception cref="FormatException">Incomplete code.</exception>
    private static char Code(string format, ref int position, out bool plain)
    {
        position++;
        if (position == format.Length)
        {
            throw new FormatException("Incomplete date format.");
        }

        plain = format[position] == '-';
        position += plain ? 1 : 0;
        return position < format.Length ? format[position] : throw new FormatException("Incomplete unpadded date field.");
    }

    /// <summary>Resolves fields with optional leading zeroes.</summary>
    /// <param name="code">Field.</param>
    /// <returns>Layout.</returns>
    /// <exception cref="FormatException">Unsupported unpadded field.</exception>
    private static string Unpadded(char code) => code switch
    {
        'd' => "%d", 'm' => "%M", 'H' => "%H", 'I' => "%h", 'M' => "%m", 'S' => "%s",
        _ => throw new FormatException("Unsupported unpadded date field."),
    };

    /// <summary>Creates an isolated invariant calendar.</summary>
    /// <returns>Culture with explicit year cutoff.</returns>
    private static CultureInfo Culture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        const int yearLimit = 2068;
        culture.DateTimeFormat.Calendar.TwoDigitYearMax = yearLimit;
        return CultureInfo.ReadOnly(culture);
    }

    /// <summary>Truncates nine-digit nanoseconds to seven DateTime fractional digits.</summary>
    /// <param name="text">Input.</param>
    /// <returns>Normalized input.</returns>
    private static string Nanoseconds(string text)
    {
        const int width = 9;
        const int discarded = 2;
        if (text.Length < width)
        {
            return text;
        }

        foreach (var character in text.AsSpan(text.Length - width))
        {
            if (!char.IsAsciiDigit(character))
            {
                return text;
            }
        }

        return text.Remove(text.Length - discarded, discarded);
    }

    /// <summary>Reads a timestamp using the cached layout.</summary>
    /// <param name="cached">Translated pattern.</param>
    /// <param name="text">Source text.</param>
    /// <returns>Timestamp or null for invalid data.</returns>
    private static object? Read(Layout cached, string text)
    {
        if (cached.Selection is { } selection)
        {
            return SqlDateZone.Parse(
                text,
                cached.Format,
                SqlDateZone.Directive(cached.Format),
                selection,
                (input, format) => (DateTime?)Read(cached with { Format = format, Selection = null }, input));
        }

        var pattern = cached.Pattern;
        var year = cached.Year;
        text = cached.Nanos ? Nanoseconds(text) : text;
        if (!year)
        {
            text += "|1900";
            pattern += "'|'yyyy";
        }

        if (cached.Calendar)
        {
            return SqlCalendarInput.Parse(text, cached.Format, pattern, ParseCulture);
        }

        return DateTime.TryParseExact(text, pattern, ParseCulture, DateTimeStyles.NoCurrentDateDefault, out var value) ? value : null;
    }

    /// <summary>Reads the first successful layout in source order.</summary>
    /// <param name="input">Text.</param>
    /// <param name="formats">Single format or list.</param>
    /// <param name="tolerant">Return null for unmatched input.</param>
    /// <returns>Timestamp or null.</returns>
    /// <exception cref="FormatException">Invalid layout or unmatched strict input.</exception>
    private object? Parse(object? input, object? formats, bool tolerant)
    {
        if (input is null || formats is null)
        {
            return null;
        }

        if (input is not string text)
        {
            throw new FormatException("STRPTIME requires text input.");
        }

        return formats is string single ? Finish(text, single, tolerant) : ParseList(text, formats, tolerant);
    }

    /// <summary>Tries list layouts in source order.</summary>
    /// <param name="text">Input.</param>
    /// <param name="formats">Ordered layouts.</param>
    /// <param name="tolerant">Ignore data mismatches.</param>
    /// <returns>Parsed timestamp.</returns>
    /// <exception cref="FormatException">Invalid formats or unmatched strict input.</exception>
    private object? ParseList(string text, object formats, bool tolerant)
    {
        if (formats is not IList list || formats is byte[] || list.Count == 0)
        {
            throw new FormatException("Expected a nonempty format list.");
        }

        var aware = SqlDateZone.Aware(list);
        for (var i = 0; i < list.Count; i++)
        {
            var format = (string)list[i]!;
            var value = Finish(text, format, true);
            if (value is not null)
            {
                return aware && value is DateTime timestamp ? new DateTimeOffset(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc)) : value;
            }
        }

        return tolerant ? null : throw new FormatException("Input did not match any date format.");
    }

    /// <summary>Attempts one layout.</summary>
    /// <param name="text">Input.</param>
    /// <param name="format">SQL layout.</param>
    /// <param name="tolerant">Ignore data mismatch.</param>
    /// <returns>Timestamp or null.</returns>
    /// <exception cref="FormatException">Unmatched strict input.</exception>
    private object? Finish(string text, string format, bool tolerant)
    {
        var cached = Volatile.Read(ref _last);
        if (cached?.Format != format)
        {
            var prior = Volatile.Read(ref _previous);
            cached = prior?.Format == format
                ? prior
                : new(format, Pattern(format, out var hasYear, out var nanos, out var calendar), hasYear, nanos, calendar, SqlDateZone.Selection(format));
            Volatile.Write(ref _previous, Volatile.Read(ref _last));
            Volatile.Write(ref _last, cached);
        }

        var result = Read(cached, text);
        return result is not null || tolerant ? result : throw new FormatException("Input did not match its date format.");
    }

    /// <summary>Cached immutable translated layout.</summary>
    /// <param name="Format">SQL format.</param>
    /// <param name="Pattern">Translated pattern.</param>
    /// <param name="Year">Whether a year occurs.</param>
    /// <param name="Nanos">Whether trailing nanoseconds occur.</param>
    /// <param name="Calendar">Whether the layout contains calendar offsets.</param>
    /// <param name="Selection">Cached timezone token selector.</param>
    private sealed record Layout(string Format, string Pattern, bool Year, bool Nanos, bool Calendar, SqlDateZoneSelection? Selection);
}
