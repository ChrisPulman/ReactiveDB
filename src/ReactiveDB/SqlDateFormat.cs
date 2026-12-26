// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Formats SQL dates and timestamps from exact Gregorian fields without consulting the machine culture or time zone.</summary>
internal static class SqlDateFormat
{
    /// <summary>Two-digit numeric pattern.</summary>
    private const string TwoDigits = "D2";

    /// <summary>Width of a space-padded day of the month.</summary>
    private const int FieldWidth = 2;

    /// <summary>Days in a week.</summary>
    private const int DaysPerWeek = 7;

    /// <summary>Invariant English calendar names.</summary>
    private static readonly DateTimeFormatInfo Names = CultureInfo.InvariantCulture.DateTimeFormat;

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

        if (!SqlExtendedTemporal.IsCalendar(left))
        {
            throw new FormatException("Expected a DATE or TIMESTAMP.");
        }

        var format = right as string ?? throw new FormatException("Expected a format string.");
        return left is SqlExtendedTemporal { IsInfinite: true } infinity ? infinity.ToString() : Render(Civil.From(left), format);
    }

    /// <summary>Copies literal spans and writes fields into a stack buffer that grows for long output.</summary>
    /// <param name="date">Calendar fields.</param>
    /// <param name="format">Format string.</param>
    /// <returns>Formatted result.</returns>
    /// <exception cref="FormatException">Incomplete field.</exception>
    private static string Render(in Civil date, ReadOnlySpan<char> format)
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

            if (!Number(ref output, date, format[0], plain))
            {
                Text(ref output, date, format[0], plain);
            }

            format = format[1..];
        }

        output.AppendFormatted(format);
        return output.ToStringAndClear();
    }

    /// <summary>Writes a numeric field, padded unless the unpadded form was requested.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="date">Calendar fields.</param>
    /// <param name="code">Format code.</param>
    /// <param name="plain">Whether leading zeroes are omitted.</param>
    /// <returns>Whether the code is numeric.</returns>
    private static bool Number(ref DefaultInterpolatedStringHandler output, in Civil date, char code, bool plain)
    {
        const int hoursPerHalfDay = 12;
        const int centuryYears = 100;
        var weekday = date.DayOfWeek;
        var monday = (weekday + DaysPerWeek - 1) % DaysPerWeek;
        var hour = (int)(date.Clock / SqlExtendedTemporal.NanosPerHour);
        (long Value, string? Pattern) field = code switch
        {
            'd' => (date.Day, TwoDigits),
            'm' => (date.Month, TwoDigits),
            'y' => (date.Year - ((long)SqlExtendedTemporal.FloorDivide(date.Year, centuryYears) * centuryYears), TwoDigits),
            'H' => (hour, TwoDigits),
            'I' => (hour % hoursPerHalfDay == 0 ? hoursPerHalfDay : hour % hoursPerHalfDay, TwoDigits),
            'M' => (date.Clock % SqlExtendedTemporal.NanosPerHour / SqlExtendedTemporal.NanosPerMinute, TwoDigits),
            'S' => (date.Clock % SqlExtendedTemporal.NanosPerMinute / SqlExtendedTemporal.NanosPerSecond, TwoDigits),
            'j' => (date.DayOfYear, "D3"),
            'U' => ((date.DayOfYear + DaysPerWeek - 1 - weekday) / DaysPerWeek, TwoDigits),
            'W' => ((date.DayOfYear + DaysPerWeek - 1 - monday) / DaysPerWeek, TwoDigits),
            _ => (0, null),
        };
        if (field.Pattern is null)
        {
            return false;
        }

        output.AppendFormatted(field.Value, plain ? "D" : field.Pattern);
        return true;
    }

    /// <summary>Writes names, fractions, composites and fields without an unpadded form.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="date">Calendar fields.</param>
    /// <param name="code">Format code.</param>
    /// <param name="plain">Whether the unpadded form was requested.</param>
    /// <exception cref="FormatException">Unknown or unpaddable code.</exception>
    private static void Text(ref DefaultInterpolatedStringHandler output, in Civil date, char code, bool plain)
    {
        if (plain)
        {
            throw new FormatException("Invalid unpadded date format code.");
        }

        const int halfDay = 12;
        var fraction = date.Clock % SqlExtendedTemporal.NanosPerSecond;
        var text = code switch
        {
            'a' => Names.AbbreviatedDayNames[date.DayOfWeek],
            'A' => Names.DayNames[date.DayOfWeek],
            'b' or 'h' => Names.AbbreviatedMonthNames[date.Month - 1],
            'B' => Names.MonthNames[date.Month - 1],
            'e' => date.Day.ToString(CultureInfo.InvariantCulture).PadLeft(FieldWidth),
            'Y' => Year(date.Year),
            'G' => Year(SqlIsoCalendar.IsoWeek(date.Days).Year),
            'V' => SqlIsoCalendar.IsoWeek(date.Days).Week.ToString(TwoDigits, CultureInfo.InvariantCulture),
            'w' => date.DayOfWeek.ToString(CultureInfo.InvariantCulture),
            'u' => (((date.DayOfWeek + DaysPerWeek - 1) % DaysPerWeek) + 1).ToString(CultureInfo.InvariantCulture),
            'p' => date.Clock / SqlExtendedTemporal.NanosPerHour < halfDay ? "AM" : "PM",
            'g' => (fraction / SqlExtendedTemporal.NanosPerMillisecond).ToString("D3", CultureInfo.InvariantCulture),
            'f' => (fraction / SqlExtendedTemporal.NanosPerMicrosecond).ToString("D6", CultureInfo.InvariantCulture),
            'n' => fraction.ToString("D9", CultureInfo.InvariantCulture),
            'x' => Render(date, "%Y-%m-%d"),
            'T' or 'X' => Render(date, "%H:%M:%S"),
            'c' => Render(date, "%Y-%m-%d %H:%M:%S"),
            '%' => "%",
            't' => "\t",
            'N' => "\n",
            'z' => date.Offset,
            'Z' => date.Zone,
            _ => throw new FormatException("Unknown date format code."),
        };
        output.AppendFormatted(text);
    }

    /// <summary>Writes an astronomical year with at least four digits and a sign before year one.</summary>
    /// <param name="year">Astronomical year, where zero is 1 BC.</param>
    /// <returns>Year text.</returns>
    private static string Year(long year) => year < 0
        ? string.Create(CultureInfo.InvariantCulture, $"-{-year:D4}")
        : year.ToString("D4", CultureInfo.InvariantCulture);

    /// <summary>Exact proleptic Gregorian fields of a finite date or timestamp.</summary>
    /// <param name="Year">Astronomical year.</param>
    /// <param name="Month">One-based month.</param>
    /// <param name="Day">One-based day of the month.</param>
    /// <param name="Days">Unix epoch day.</param>
    /// <param name="Clock">Nanoseconds since midnight.</param>
    private readonly record struct Civil(long Year, int Month, int Day, long Days, long Clock)
    {
        /// <summary>Gets the numeric offset, which is zero for unzoned values.</summary>
        internal string Offset { get; private init; } = "+00";

        /// <summary>Gets the session zone name, which is empty for unzoned values and in UTC.</summary>
        internal string Zone { get; private init; } = string.Empty;

        /// <summary>Gets the Sunday-based day of the week.</summary>
        internal int DayOfWeek => (SqlIsoCalendar.MondayIndex(Days) + 1) % DaysPerWeek;

        /// <summary>Gets the one-based day of the year.</summary>
        internal int DayOfYear => (int)(Days - SqlGregorian.Days(Year, 1, 1)) + 1;

        /// <summary>Reads the session or unzoned fields of a finite calendar value.</summary>
        /// <param name="value">Finite date or timestamp.</param>
        /// <returns>Calendar fields.</returns>
        internal static Civil From(object value)
        {
            var zone = SqlSessionZone.For(value);
            var nanos = SqlExtendedTemporal.EpochNanoseconds(zone?.Render(value) ?? value);
            var days = (long)SqlExtendedTemporal.FloorDivide(nanos, SqlExtendedTemporal.NanosPerDay);
            var (year, month, day) = SqlGregorian.Fields(days);
            var result = new Civil(year, month, day, days, (long)(nanos - ((Int128)days * SqlExtendedTemporal.NanosPerDay)));
            return zone is null ? result : result with { Offset = zone.OffsetText(value, false), Zone = zone.Name };
        }
    }
}
