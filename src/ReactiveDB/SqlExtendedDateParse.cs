// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses strptime layouts into exact timestamps beyond the CLR calendar range and below its tick precision.</summary>
internal static class SqlExtendedDateParse
{
    /// <summary>Digits in a padded year and the year width when another field follows without a separator.</summary>
    private const int CompactYearDigits = 4;

    /// <summary>Largest year width accepted before a separator or the end of input.</summary>
    private const int YearDigits = 6;

    /// <summary>Digits in two-digit fields.</summary>
    private const int TwoDigits = 2;

    /// <summary>Two-digit years up to this value belong to the 2000s.</summary>
    private const int TwoDigitPivot = 68;

    /// <summary>Hours in half a day.</summary>
    private const int HalfDay = 12;

    /// <summary>Invariant English month names.</summary>
    private static readonly DateTimeFormatInfo Names = CultureInfo.InvariantCulture.DateTimeFormat;

    /// <summary>Numeric fields with their padded widths.</summary>
    private static readonly FrozenDictionary<char, (Slot Slot, int Width)> Numeric = new Dictionary<char, (Slot Slot, int Width)>
    {
        ['m'] = (Slot.Month, TwoDigits),
        ['d'] = (Slot.Day, TwoDigits),
        ['H'] = (Slot.Hour, TwoDigits),
        ['I'] = (Slot.Hour, TwoDigits),
        ['M'] = (Slot.Minute, TwoDigits),
        ['S'] = (Slot.Second, TwoDigits),
        ['j'] = (Slot.DayOfYear, 3),
    }.ToFrozenDictionary();

    /// <summary>Parsed field positions.</summary>
    private enum Slot
    {
        /// <summary>Astronomical year.</summary>
        Year = 0,

        /// <summary>One-based month.</summary>
        Month = 1,

        /// <summary>One-based day of the month.</summary>
        Day = 2,

        /// <summary>One-based day of the year, or minus one when absent.</summary>
        DayOfYear = 3,

        /// <summary>Hour field.</summary>
        Hour = 4,

        /// <summary>Minute field.</summary>
        Minute = 5,

        /// <summary>Second field.</summary>
        Second = 6,

        /// <summary>Nanoseconds within the second.</summary>
        Fraction = 7,

        /// <summary>Zero for 24-hour clocks, one for AM and two for PM.</summary>
        Meridiem = 8,

        /// <summary>Bit set of numeric slots already read.</summary>
        Seen = 9,

        /// <summary>ISO week year.</summary>
        IsoYear = 10,

        /// <summary>Week index.</summary>
        Week = 11,

        /// <summary>Sunday-based weekday.</summary>
        Weekday = 12,

        /// <summary>Week numbering directive.</summary>
        WeekUnit = 13,
    }

    /// <summary>Parses text that must match the whole layout.</summary>
    /// <param name="text">Input.</param>
    /// <param name="format">Validated strptime layout.</param>
    /// <param name="nanoseconds">Return a nanosecond timestamp instead of the microsecond TIMESTAMP domain.</param>
    /// <param name="deferRange">Preserve the wall clock until its timezone offset is applied.</param>
    /// <returns>Timestamp, or null when the input does not match or names a nonexistent date.</returns>
    internal static object? Parse(string text, string format, bool nanoseconds, bool deferRange = false)
    {
        const int defaultYear = 1900;
        const int slots = 14;
        Span<long> fields = stackalloc long[slots];
        fields.Clear();
        fields[(int)Slot.Year] = defaultYear;
        fields[(int)Slot.Month] = 1;
        fields[(int)Slot.Day] = 1;
        fields[(int)Slot.DayOfYear] = -1;
        var position = 0;
        if (!Read(text, ref position, format, fields) || position != text.Length || !Clock(fields))
        {
            return null;
        }

        try
        {
            var date = Day(fields);
            if (!MatchesWeekday(date, fields))
            {
                return null;
            }

            var nanos = ((Int128)date * SqlExtendedTemporal.NanosPerDay) + (Hour(fields) * SqlExtendedTemporal.NanosPerHour)
                + (fields[(int)Slot.Minute] * SqlExtendedTemporal.NanosPerMinute) + (fields[(int)Slot.Second] * SqlExtendedTemporal.NanosPerSecond) + fields[(int)Slot.Fraction];
            if (deferRange)
            {
                return nanoseconds ? new NanosecondTimestamp(nanos, false) : (object)nanos;
            }

            return nanoseconds
                ? SqlExtendedTemporal.FromCount(checked((long)nanos), SqlTemporalUnit.Nanosecond)
                : SqlExtendedTemporal.Finite(nanos, SqlTemporalUnit.Microsecond);
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>Checks the supplied weekday of an explicit calendar date.</summary>
    /// <param name="date">Epoch day.</param>
    /// <param name="fields">Parsed date fields.</param>
    /// <returns>Whether the weekday matches or is absent.</returns>
    private static bool MatchesWeekday(long date, ReadOnlySpan<long> fields)
    {
        const int daysInWeek = 7;
        return (fields[(int)Slot.Seen] & (1L << (int)Slot.Weekday)) == 0
            || fields[(int)Slot.Weekday] == (SqlIsoCalendar.MondayIndex(date) + 1) % daysInWeek;
    }

    /// <summary>Finds the epoch day from a calendar date or a day of the year.</summary>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Epoch day.</returns>
    /// <exception cref="FormatException">The date does not exist.</exception>
    private static long Day(ReadOnlySpan<long> fields)
    {
        var year = fields[(int)Slot.Year];
        var dayOfYear = fields[(int)Slot.DayOfYear];
        if (fields[(int)Slot.WeekUnit] != 0 || (fields[(int)Slot.Seen] & (1L << (int)Slot.IsoYear)) != 0)
        {
            return WeekDay(fields);
        }

        if (dayOfYear < 0)
        {
            return SqlGregorian.Days(year, (int)fields[(int)Slot.Month], (int)fields[(int)Slot.Day]);
        }

        var day = SqlGregorian.Days(year, 1, 1) + dayOfYear - 1;
        return SqlGregorian.Fields(day).Year == year ? day : throw new FormatException("Day of year is outside the year.");
    }

    /// <summary>Resolves a complete week layout and rejects competing calendar fields.</summary>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Epoch day.</returns>
    /// <exception cref="FormatException">The layout is incomplete or conflicting.</exception>
    private static long WeekDay(ReadOnlySpan<long> fields)
    {
        var seen = fields[(int)Slot.Seen];
        var unit = (char)fields[(int)Slot.WeekUnit];
        var iso = unit is default(char) or 'V';
        const long calendar = (1L << (int)Slot.Month) | (1L << (int)Slot.Day) | (1L << (int)Slot.DayOfYear);
        var required = 1L << (int)(iso ? Slot.IsoYear : Slot.Year);
        var forbidden = calendar | (1L << (int)(iso ? Slot.Year : Slot.IsoYear));
        if ((seen & required) != required || (seen & forbidden) != 0)
        {
            throw new FormatException("Conflicting or incomplete week date layout.");
        }

        var weekday = unit == 'U' ? 0 : 1;
        if ((seen & (1L << (int)Slot.Weekday)) != 0)
        {
            weekday = (int)fields[(int)Slot.Weekday];
        }

        var week = unit == default ? 1 : (int)fields[(int)Slot.Week];
        return SqlExtendedWeeks.Day(fields[(int)Slot.Year], fields[(int)Slot.IsoYear], iso ? 'V' : unit, week, weekday);
    }

    /// <summary>Reads a week number or weekday and preserves its numbering convention.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="code">Week directive.</param>
    /// <param name="plain">Whether padding is optional.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether a unique valid field was read.</returns>
    private static bool Week(string text, ref int position, char code, bool plain, Span<long> fields)
    {
        const int daysPerWeek = 7;
        var weekday = code is 'u' or 'w';
        if (!Once(text, ref position, new(weekday ? Slot.Weekday : Slot.Week, weekday ? 1 : TwoDigits), plain, fields))
        {
            return false;
        }

        if (!weekday)
        {
            fields[(int)Slot.WeekUnit] = code;
            return true;
        }

        var value = fields[(int)Slot.Weekday];
        fields[(int)Slot.Weekday] = value % daysPerWeek;
        return code == 'u' ? value is >= 1 and <= daysPerWeek : value < daysPerWeek;
    }

    /// <summary>Converts a 12-hour clock to 24 hours.</summary>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Hour of the day.</returns>
    private static long Hour(ReadOnlySpan<long> fields) => fields[(int)Slot.Meridiem] switch
    {
        0 => fields[(int)Slot.Hour],
        1 => fields[(int)Slot.Hour] % HalfDay,
        _ => (fields[(int)Slot.Hour] % HalfDay) + HalfDay,
    };

    /// <summary>Checks clock fields and the 12-hour range when a meridiem marker is present.</summary>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether the clock exists.</returns>
    private static bool Clock(ReadOnlySpan<long> fields)
    {
        const int lastHour = 23;
        const int lastMinute = 59;
        var hour = fields[(int)Slot.Hour];
        var hourValid = fields[(int)Slot.Meridiem] == 0 ? hour <= lastHour : hour is >= 1 and <= HalfDay;
        return hourValid && fields[(int)Slot.Minute] <= lastMinute && fields[(int)Slot.Second] <= lastMinute;
    }

    /// <summary>Matches a layout against the input from the current position.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="format">Layout.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether the layout matched.</returns>
    private static bool Read(string text, ref int position, string format, Span<long> fields)
    {
        for (var i = 0; i < format.Length; i++)
        {
            if (format[i] != '%')
            {
                if (position == text.Length || text[position] != format[i])
                {
                    return false;
                }

                position++;
                continue;
            }

            i++;
            var plain = format[i] == '-';
            i += plain ? 1 : 0;
            var compact = i + 1 < format.Length && format[i + 1] == '%';
            if (!Field(text, ref position, format[i], new(plain, compact), fields))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads one field.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="code">Format code.</param>
    /// <param name="layout">Padding and adjacency of the field.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether the field matched.</returns>
    private static bool Field(string text, ref int position, char code, Shape layout, Span<long> fields) =>
        Numeric.TryGetValue(code, out var numeric)
            ? Once(text, ref position, numeric, layout.Plain, fields)
            : Directive(text, ref position, code, layout, fields);

    /// <summary>Reads a field that requires more than a fixed numeric slot.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Current offset.</param>
    /// <param name="code">Calendar directive.</param>
    /// <param name="layout">Padding and adjacency.</param>
    /// <param name="fields">Parsed values.</param>
    /// <returns>Whether the directive matched.</returns>
    private static bool Directive(string text, ref int position, char code, Shape layout, Span<long> fields) =>
        code switch
        {
            'Y' or 'G' => Year(text, ref position, code, layout, fields),
            'V' or 'U' or 'W' or 'u' or 'w' => Week(text, ref position, code, layout.Plain, fields),
            'y' => ShortYear(text, ref position, fields),
            'g' or 'f' or 'n' => Fraction(text, ref position, code, fields),
            'p' => Meridiem(text, ref position, fields),
            _ => Composite(text, ref position, code, fields),
        };

    /// <summary>Reads a composite calendar or literal field.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Current offset.</param>
    /// <param name="code">Calendar directive.</param>
    /// <param name="fields">Parsed values.</param>
    /// <returns>Whether the directive matched.</returns>
    private static bool Composite(string text, ref int position, char code, Span<long> fields) =>
        code switch
        {
            'a' or 'A' => NamedDay(text, ref position, code, fields),
            'b' or 'h' or 'B' => Month(text, ref position, fields),
            'T' or 'X' => Read(text, ref position, "%H:%M:%S", fields),
            'x' => Read(text, ref position, "%Y-%m-%d", fields),
            'c' => Read(text, ref position, "%Y-%m-%d %H:%M:%S", fields),
            '%' => Literal(text, ref position),
            _ => false,
        };

    /// <summary>Reads a numeric field that may appear only once.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="numeric">Destination slot and padded width.</param>
    /// <param name="plain">Whether leading zeroes are optional.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether the field matched for the first time.</returns>
    private static bool Once(string text, ref int position, (Slot Slot, int Width) numeric, bool plain, Span<long> fields)
    {
        var bit = 1L << (int)numeric.Slot;
        var repeated = (fields[(int)Slot.Seen] & bit) != 0;
        fields[(int)Slot.Seen] |= bit;
        return !repeated && Number(text, ref position, plain ? 1 : numeric.Width, numeric.Width, out fields[(int)numeric.Slot]);
    }

    /// <summary>Reads a literal percent sign.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <returns>Whether a percent sign was present.</returns>
    private static bool Literal(string text, ref int position)
    {
        if (position == text.Length || text[position] != '%')
        {
            return false;
        }

        position++;
        return true;
    }

    /// <summary>Reads a signed astronomical year of at least four digits.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="code">Calendar or ISO year directive.</param>
    /// <param name="layout">Year width policy.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether a year was present.</returns>
    private static bool Year(string text, ref int position, char code, Shape layout, Span<long> fields)
    {
        var slot = code == 'Y' ? Slot.Year : Slot.IsoYear;
        if ((fields[(int)Slot.Seen] & (1L << (int)slot)) != 0)
        {
            return false;
        }

        fields[(int)Slot.Seen] |= 1L << (int)slot;
        var negative = position < text.Length && text[position] == '-';
        position += negative ? 1 : 0;
        var read = Number(text, ref position, CompactYearDigits, layout.Compact ? CompactYearDigits : YearDigits, out var magnitude);
        fields[(int)slot] = negative ? -magnitude : magnitude;
        return read;
    }

    /// <summary>Reads a two-digit year using the documented 2068 pivot.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether two digits were present.</returns>
    private static bool ShortYear(string text, ref int position, Span<long> fields)
    {
        if ((fields[(int)Slot.Seen] & 1L) != 0)
        {
            return false;
        }

        fields[(int)Slot.Seen] |= 1L;
        const int twentiethCentury = 1900;
        const int twentyFirstCentury = 2000;
        var read = Number(text, ref position, TwoDigits, TwoDigits, out var year);
        fields[(int)Slot.Year] = year + (year <= TwoDigitPivot ? twentyFirstCentury : twentiethCentury);
        return read;
    }

    /// <summary>Reads a bounded run of ASCII digits.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="minimum">Smallest digit count.</param>
    /// <param name="maximum">Largest digit count.</param>
    /// <param name="value">Parsed value.</param>
    /// <returns>Whether enough digits were present.</returns>
    private static bool Number(string text, ref int position, int minimum, int maximum, out long value)
    {
        const int radix = 10;
        value = 0;
        var start = position;
        while (position < text.Length && position - start < maximum && char.IsAsciiDigit(text[position]))
        {
            value = (value * radix) + (text[position] - '0');
            position++;
        }

        return position - start >= minimum;
    }

    /// <summary>Reads up to a fixed number of fractional digits and scales them to nanoseconds.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="code">Millisecond, microsecond or nanosecond code.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether at least one digit was present.</returns>
    private static bool Fraction(string text, ref int position, char code, Span<long> fields)
    {
        const int millisecondDigits = 3;
        const int microsecondDigits = 6;
        const int nanosecondDigits = 9;
        const int radix = 10;
        var digits = code switch
        {
            'g' => millisecondDigits,
            'f' => microsecondDigits,
            _ => nanosecondDigits,
        };
        var start = position;
        var read = Number(text, ref position, 1, digits, out var value);
        for (var width = position - start; width < nanosecondDigits; width++)
        {
            value *= radix;
        }

        fields[(int)Slot.Fraction] = value;
        return read;
    }

    /// <summary>Reads AM or PM.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether a marker was present.</returns>
    private static bool Meridiem(string text, ref int position, Span<long> fields)
    {
        const int pm = 2;
        var span = text.AsSpan(position);
        var meridiem = span.StartsWith("AM", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        meridiem = span.StartsWith("PM", StringComparison.OrdinalIgnoreCase) ? pm : meridiem;
        position += meridiem == 0 ? 0 : TwoDigits;
        fields[(int)Slot.Meridiem] = meridiem;
        return meridiem != 0;
    }

    /// <summary>Reads a full or abbreviated invariant weekday without allocating arrays.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Current offset.</param>
    /// <param name="code">Weekday format code.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether a weekday matched once.</returns>
    private static bool NamedDay(string text, ref int position, char code, Span<long> fields)
    {
        const long mask = 1L << (int)Slot.Weekday;
        if ((fields[(int)Slot.Seen] & mask) != 0)
        {
            return false;
        }

        for (var day = DayOfWeek.Sunday; day <= DayOfWeek.Saturday; day++)
        {
            var name = code == 'a' ? Names.GetAbbreviatedDayName(day) : Names.GetDayName(day);
            if (!text.AsSpan(position).StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            position += name.Length;
            fields[(int)Slot.Seen] |= mask;
            fields[(int)Slot.Weekday] = (long)day;
            return true;
        }

        return false;
    }

    /// <summary>Reads an invariant English full or abbreviated month name.</summary>
    /// <param name="text">Input.</param>
    /// <param name="position">Input position.</param>
    /// <param name="fields">Parsed fields.</param>
    /// <returns>Whether a month name was present.</returns>
    private static bool Month(string text, ref int position, Span<long> fields)
    {
        var span = text.AsSpan(position);
        for (var index = 0; index < TwoDigits * SqlGregorian.MonthsPerYear; index++)
        {
            var month = index % SqlGregorian.MonthsPerYear;
            var name = index < SqlGregorian.MonthsPerYear ? Names.MonthNames[month] : Names.AbbreviatedMonthNames[month];
            if (!span.StartsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            position += name.Length;
            fields[(int)Slot.Seen] |= 1L << (int)Slot.Month;
            fields[(int)Slot.Month] = month + 1;
            return true;
        }

        return false;
    }

    /// <summary>Field padding and adjacency.</summary>
    /// <param name="Plain">Whether leading zeroes are optional.</param>
    /// <param name="Compact">Whether another field follows without a separator.</param>
    private readonly record struct Shape(bool Plain, bool Compact);
}
