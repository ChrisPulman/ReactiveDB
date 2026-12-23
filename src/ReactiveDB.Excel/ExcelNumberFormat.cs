// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies temporal worksheet number formats.</summary>
internal static class ExcelNumberFormat
{
    /// <summary>First built-in date format identifier.</summary>
    private const int FirstDate = 14;

    /// <summary>Last built-in date format identifier.</summary>
    private const int LastDate = 17;

    /// <summary>First built-in time format identifier.</summary>
    private const int FirstTime = 18;

    /// <summary>Last standard built-in time format identifier.</summary>
    private const int LastTime = 21;

    /// <summary>Built-in date and time format identifier.</summary>
    private const int TimestampFormat = 22;

    /// <summary>Built-in minute and second format identifier.</summary>
    private const int MinuteSecondFormat = 45;

    /// <summary>Built-in elapsed time format identifier.</summary>
    private const int ElapsedFormat = 46;

    /// <summary>Built-in fractional second format identifier.</summary>
    private const int FractionalSecondFormat = 47;

    /// <summary>Minimum number of month letters for a month name.</summary>
    private const int MonthNameLength = 3;

    /// <summary>Intermediate parts detected while scanning a format.</summary>
    [Flags]
    private enum Parts
    {
        /// <summary>No temporal tokens.</summary>
        None = 0,

        /// <summary>Unambiguous date token.</summary>
        Date = 1 << 0,

        /// <summary>Unambiguous clock token.</summary>
        Time = 1 << 1,

        /// <summary>Month or minute token.</summary>
        AmbiguousMonth = 1 << 2,

        /// <summary>Elapsed-time token.</summary>
        Elapsed = 1 << 3,
    }

    /// <summary>Classifies an Excel built-in number format.</summary>
    /// <param name="id">Built-in format identifier.</param>
    /// <returns>The temporal interpretation, or an ordinary number.</returns>
    internal static ExcelTemporalKind BuiltIn(int id) => id switch
    {
        >= FirstDate and <= LastDate => ExcelTemporalKind.Date,
        >= FirstTime and <= LastTime or MinuteSecondFormat or FractionalSecondFormat => ExcelTemporalKind.Time,
        TimestampFormat => ExcelTemporalKind.Timestamp,
        ElapsedFormat => ExcelTemporalKind.Duration,
        _ => ExcelTemporalKind.Number,
    };

    /// <summary>Classifies the first section of a custom Excel number format.</summary>
    /// <param name="code">Custom format code.</param>
    /// <returns>The temporal interpretation, or an ordinary number.</returns>
    internal static ExcelTemporalKind Custom(string code)
    {
        var flags = Parts.None;
        for (var index = 0; index < code.Length; index++)
        {
            if (code[index] == ';')
            {
                break;
            }

            flags |= ReadPart(code, ref index);
        }

        if ((flags & Parts.Elapsed) != 0)
        {
            return ExcelTemporalKind.Duration;
        }

        if ((flags & Parts.AmbiguousMonth) != 0 && (flags & Parts.Time) == 0)
        {
            flags |= Parts.Date;
        }

        return (flags & (Parts.Date | Parts.Time)) switch
        {
            Parts.Date => ExcelTemporalKind.Date,
            Parts.Time => ExcelTemporalKind.Time,
            Parts.Date | Parts.Time => ExcelTemporalKind.Timestamp,
            _ => ExcelTemporalKind.Number,
        };
    }

    /// <summary>Reads one format token and skips any literal content it owns.</summary>
    /// <param name="code">Complete format code.</param>
    /// <param name="index">Current character, advanced over the token.</param>
    /// <returns>Classification flags contributed by the token.</returns>
    private static Parts ReadPart(string code, ref int index)
    {
        var current = char.ToLowerInvariant(code[index]);
        if (current == '"')
        {
            var end = code.IndexOf('"', index + 1);
            index = end < 0 ? code.Length : end;
            return Parts.None;
        }

        if (current is '\\' or '_' or '*')
        {
            index++;
            return Parts.None;
        }

        if (current == '[')
        {
            return Bracket(code, ref index);
        }

        if (current == 'a' && ClockMarker(code, ref index))
        {
            return Parts.Time;
        }

        return current == 'm' ? Month(code, ref index) : Field(current);
    }

    /// <summary>Reads a month or minute token.</summary>
    /// <param name="code">Complete format code.</param>
    /// <param name="index">Token start, advanced to its end.</param>
    /// <returns>Date for month names, otherwise an ambiguous month or minute.</returns>
    private static Parts Month(string code, ref int index)
    {
        var start = index;
        while (index + 1 < code.Length && char.ToLowerInvariant(code[index + 1]) == 'm')
        {
            index++;
        }

        return index - start + 1 >= MonthNameLength ? Parts.Date : Parts.AmbiguousMonth;
    }

    /// <summary>Classifies unambiguous calendar and clock symbols.</summary>
    /// <param name="symbol">Lowercase format character.</param>
    /// <returns>The associated format flag.</returns>
    private static Parts Field(char symbol) => symbol switch
    {
        'y' or 'd' => Parts.Date,
        'h' or 's' => Parts.Time,
        _ => Parts.None,
    };

    /// <summary>Recognizes elapsed-time brackets while ignoring colors and conditions.</summary>
    /// <param name="code">Complete format code.</param>
    /// <param name="index">Opening bracket, advanced to its closing bracket.</param>
    /// <returns>Elapsed-time flag when applicable.</returns>
    private static Parts Bracket(string code, ref int index)
    {
        var end = code.IndexOf(']', index + 1);
        if (end < 0)
        {
            index = code.Length;
            return Parts.None;
        }

        var content = code.AsSpan(index + 1, end - index - 1);
        index = end;
        if (content.IsEmpty)
        {
            return Parts.None;
        }

        var unit = char.ToLowerInvariant(content[0]);
        if (unit is not ('h' or 'm' or 's'))
        {
            return Parts.None;
        }

        foreach (var character in content)
        {
            if (char.ToLowerInvariant(character) != unit)
            {
                return Parts.None;
            }
        }

        return Parts.Elapsed;
    }

    /// <summary>Recognizes AM/PM and A/P clock markers.</summary>
    /// <param name="code">Complete format code.</param>
    /// <param name="index">Marker start, advanced when recognized.</param>
    /// <returns>Whether a clock marker was found.</returns>
    private static bool ClockMarker(string code, ref int index)
    {
        var remaining = code.AsSpan(index);
        if (remaining.StartsWith("AM/PM", StringComparison.OrdinalIgnoreCase))
        {
            index += "AM/PM".Length - 1;
            return true;
        }

        if (remaining.StartsWith("A/P", StringComparison.OrdinalIgnoreCase))
        {
            index += "A/P".Length - 1;
            return true;
        }

        return false;
    }
}
