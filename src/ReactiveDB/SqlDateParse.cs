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
            declaration = DeclaredType(format);
        }
        else if (args[1].Target is SqlDeclaredReader<T> { Constant: IList formats })
        {
            declaration = SqlDateZone.Aware(formats) ? "TIMESTAMPTZ" : "TIMESTAMP";
        }

        return SqlDeclaredReader<T>.Bind(row => parser.Parse(args[0](row), args[1](row), tolerant), declaration);
    }

    /// <summary>Selects the declared type of a constant layout.</summary>
    /// <param name="format">Layout.</param>
    /// <returns>TIMESTAMPTZ when the layout reads a zone, TIMESTAMP_NS when it reads nanoseconds, otherwise TIMESTAMP.</returns>
    internal static string DeclaredType(string format) => SqlDateZone.Directive(format) >= 0 ? "TIMESTAMPTZ" : Declaration(format);

    /// <summary>Reads text with one layout.</summary>
    /// <param name="text">Input.</param>
    /// <param name="format">SQL layout.</param>
    /// <returns>Timestamp, or null when the text does not match.</returns>
    /// <exception cref="FormatException">The layout is invalid.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? TryRead(string text, string format) => Finish(text, format, true);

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
                nanos = Nanosecond(format, i, nanos);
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

    /// <summary>Validates the position and uniqueness of a fractional nanosecond field.</summary>
    /// <param name="format">SQL layout.</param>
    /// <param name="position">Field position.</param>
    /// <param name="repeated">Whether a nanosecond field was already seen.</param>
    /// <returns>True for a valid nanosecond directive.</returns>
    /// <exception cref="FormatException">The directive is repeated or misplaced.</exception>
    private static bool Nanosecond(string format, int position, bool repeated)
    {
        if (repeated || (position != format.Length - 1 && SqlDateZone.Directive(format) < 0))
        {
            throw new FormatException("A single nanosecond field must be last unless a timezone field is present.");
        }

        return true;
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

    /// <summary>Selects the declared type of a constant layout without a zone field.</summary>
    /// <param name="format">Layout.</param>
    /// <returns>TIMESTAMP_NS when the layout reads nanoseconds, otherwise TIMESTAMP.</returns>
    private static string Declaration(string format)
    {
        var position = format.IndexOf('%', StringComparison.Ordinal);
        while (position >= 0 && position < format.Length - 1 && format[position + 1] != 'n')
        {
            position = format.IndexOf('%', position + "%n".Length);
        }

        return position >= 0 && position < format.Length - 1 ? "TIMESTAMP_NS" : "TIMESTAMP";
    }

    /// <summary>Reads a timestamp using the cached layout.</summary>
    /// <param name="cached">Translated pattern.</param>
    /// <param name="text">Source text.</param>
    /// <returns>Timestamp or null for invalid data.</returns>
    private static object? Read(Layout cached, string text)
    {
        if (cached.Selection is not { } selection)
        {
            return ReadCalendar(cached, text, cached.Format);
        }

        if (selection.Find(text) is not { } zone)
        {
            return null;
        }

        var input = string.Concat(text.AsSpan(0, zone.Start), "!", text.AsSpan(zone.Start + zone.Length));
        var local = ReadCalendar(cached, input, selection.CalendarLayout);
        return SqlDateZone.Instant(text.AsSpan(zone.Start, zone.Length), selection.IsNumeric, local);
    }

    /// <summary>Reads a wall clock before applying any offset and checking its absolute range.</summary>
    /// <param name="cached">Cached layout.</param>
    /// <param name="text">Calendar input.</param>
    /// <param name="format">Layout with a literal in place of any timezone.</param>
    /// <returns>Parsed local value or null.</returns>
    private static object? ReadCalendar(Layout cached, string text, string format)
    {
        var deferRange = cached.Selection is not null;
        if (cached.Nanos)
        {
            return SqlExtendedDateParse.Parse(text, format, true, deferRange);
        }

        var pattern = cached.Pattern;
        var input = text;
        if (!cached.Year)
        {
            input += "|1900";
            pattern += "'|'yyyy";
        }

        var value = cached.Calendar ? SqlCalendarInput.Parse(input, format, pattern, ParseCulture) : Exact(input, pattern);
        return value ?? SqlExtendedDateParse.Parse(text, format, false, deferRange);
    }

    /// <summary>Parses a CLR-range timestamp with the translated invariant pattern.</summary>
    /// <param name="input">Text.</param>
    /// <param name="pattern">CLR pattern.</param>
    /// <returns>Timestamp or null.</returns>
    private static DateTime? Exact(string input, string pattern)
    {
        var parsed = DateTime.TryParseExact(input, pattern, ParseCulture, DateTimeStyles.NoCurrentDateDefault, out var value);
        return parsed ? value : null;
    }

    /// <summary>Resolves an unzoned successful format-list result in the session time zone.</summary>
    /// <param name="value">Successful timestamp.</param>
    /// <returns>Timestamp with exact original precision.</returns>
    private static object Promote(object value) => value switch
    {
        SqlExtendedTemporal { Unit: SqlTemporalUnit.Nanosecond } nanos => new NanosecondTimestamp(SqlSessionZone.Resolve(nanos.Nanoseconds), true),
        SqlExtendedTemporal { Unit: SqlTemporalUnit.Microsecond } or DateTime =>
            SqlExtendedTemporal.Finite(SqlSessionZone.Resolve(SqlExtendedTemporal.EpochNanoseconds(value)), SqlTemporalUnit.Instant),
        _ => value,
    };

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
            if (value is null)
            {
                continue;
            }

            return aware ? Promote(value) : value;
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
