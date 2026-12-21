// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Locates a bounded timezone field using its surrounding format without copying input.</summary>
/// <param name="format">Validated SQL layout.</param>
/// <param name="directive">Timezone directive position.</param>
internal sealed class SqlDateZoneSelection(string format, int directive)
{
    /// <summary>Fixed lexical field matching options.</summary>
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;

    /// <summary>Width of a SQL format directive.</summary>
    private const int DirectiveWidth = 2;

    /// <summary>Maximum system timezone identifier length and lexical search window.</summary>
    private const int MaximumTokenLength = 255;

    /// <summary>One or two decimal digits.</summary>
    private static readonly Regex Pair = new("[0-9]{1,2}", Options);

    /// <summary>Signed astronomical year matching the extended calendar parser.</summary>
    private static readonly Regex Year = new("-?[0-9]{4,6}", Options);

    /// <summary>Four-digit year before an adjacent directive.</summary>
    private static readonly Regex CompactYear = new("-?[0-9]{4}", Options);

    /// <summary>Single-digit weekday.</summary>
    private static readonly Regex Day = new("[0-9]", Options);

    /// <summary>Abbreviated invariant month.</summary>
    private static readonly Regex Month = new("(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)", Options);

    /// <summary>Invariant clock composite.</summary>
    private static readonly Regex Clock = new("[0-9]{2}:[0-9]{2}:[0-9]{2}", Options);

    /// <summary>Signed numeric timezone, independent of adjacent literal letters.</summary>
    private static readonly Regex Numeric = new("[+-][0-9]{2}(?::[0-9]{2}|[0-9]{2})?", Options);

    /// <summary>Valid numeric token shapes for suffix disambiguation.</summary>
    private static readonly Regex NumericWhole = new(@"\A[+-][0-9]{2}(?::[0-9]{2}|[0-9]{2})?\z", Options);

    /// <summary>System timezone identifier bounded to 255 characters.</summary>
    private static readonly Regex Named = new("[A-Za-z][A-Za-z0-9_./+-]{0,254}", Options);

    /// <summary>Fixed lexical matchers; the calendar parser performs final value validation.</summary>
    private static readonly FrozenDictionary<char, Regex> Fields = new Dictionary<char, Regex>
    {
        ['Y'] = Year, ['G'] = Year, ['y'] = new("[0-9]{2}", Options),
        ['d'] = Pair, ['m'] = Pair, ['H'] = Pair, ['I'] = Pair, ['M'] = Pair, ['S'] = Pair,
        ['V'] = Pair, ['U'] = Pair, ['W'] = Pair, ['j'] = new("[0-9]{1,3}", Options), ['u'] = Day, ['w'] = Day,
        ['a'] = new("(?:Sun|Mon|Tue|Wed|Thu|Fri|Sat)", Options),
        ['A'] = new("(?:Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday)", Options),
        ['b'] = Month, ['h'] = Month, ['B'] = new("(?:January|February|March|April|May|June|July|August|September|October|November|December)", Options),
        ['p'] = new("(?:AM|PM)", Options), ['g'] = new("[0-9]{3}", Options), ['f'] = new("[0-9]{6}", Options),
        ['n'] = new("[0-9]{1,9}", Options), ['x'] = new("-?[0-9]{4,6}-[0-9]{2}-[0-9]{2}", Options), ['T'] = Clock, ['X'] = Clock,
        ['c'] = new("-?[0-9]{4,6}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}", Options), ['%'] = new("%", Options),
    }.ToFrozenDictionary();

    /// <summary>Gets the calendar layout with the zone represented by a literal.</summary>
    internal string CalendarLayout { get; } = string.Concat(format.AsSpan(0, directive), "!", format.AsSpan(directive + DirectiveWidth));

    /// <summary>Gets a value indicating whether the zone is a numeric offset.</summary>
    internal bool IsNumeric { get; } = format[directive + 1] == 'z';

    /// <summary>Finds a timezone range with at most 255 suffix checks and no input copies.</summary>
    /// <param name="text">Input timestamp.</param>
    /// <returns>Timezone bounds, or null when the layout cannot match.</returns>
    internal (int Start, int Length)? Find(string text)
    {
        var start = 0;
        if (!Match(text, ref start, 0, directive))
        {
            return null;
        }

        var numeric = IsNumeric;
        var token = At(numeric ? Numeric : Named, text, start);
        if (token == 0)
        {
            return null;
        }

        var suffix = directive + DirectiveWidth;
        return suffix == format.Length
            ? Complete(text, start, token)
            : FindSuffix(text, start, token, suffix, numeric);
    }

    /// <summary>Checks a terminal token without searching any prefixes.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="start">Token start.</param>
    /// <param name="length">Token length.</param>
    /// <returns>Complete token bounds or null.</returns>
    private static (int Start, int Length)? Complete(string text, int start, int length) =>
        start + length == text.Length ? (start, length) : null;

    /// <summary>Matches only at the current cursor within a constant-size input window.</summary>
    /// <param name="field">Fixed lexical matcher.</param>
    /// <param name="text">Input text.</param>
    /// <param name="position">Expected field position.</param>
    /// <returns>Length of the field at the cursor, or zero.</returns>
    private static int At(Regex field, string text, int position)
    {
        var input = text.AsSpan(position, Math.Min(MaximumTokenLength, text.Length - position));
        var matches = field.EnumerateMatches(input);
        return matches.MoveNext() && matches.Current.Index == 0 ? matches.Current.Length : 0;
    }

    /// <summary>Checks bounded suffix candidates before allocating normalized calendar text.</summary>
    /// <param name="text">Input timestamp.</param>
    /// <param name="start">Timezone start.</param>
    /// <param name="maximum">Maximum bounded token length.</param>
    /// <param name="suffix">Suffix format start.</param>
    /// <param name="numeric">Whether the token is numeric.</param>
    /// <returns>Validated lexical bounds or null.</returns>
    private (int Start, int Length)? FindSuffix(string text, int start, int maximum, int suffix, bool numeric)
    {
        for (var length = maximum; length > 0; length--)
        {
            if (numeric && !NumericWhole.IsMatch(text.AsSpan(start, length)))
            {
                continue;
            }

            var end = start + length;
            if (Match(text, ref end, suffix, format.Length) && end == text.Length && (numeric || SqlDateZone.Known(text.AsSpan(start, length))))
            {
                return (start, length);
            }
        }

        return null;
    }

    /// <summary>Walks literals and fixed field matchers directly over original input.</summary>
    /// <param name="text">Input timestamp.</param>
    /// <param name="position">Current text position.</param>
    /// <param name="begin">First format character.</param>
    /// <param name="end">Exclusive format end.</param>
    /// <returns>Whether the format segment matches lexically.</returns>
    private bool Match(string text, ref int position, int begin, int end)
    {
        var index = begin;
        while (index < end)
        {
            var code = format[index];
            index++;
            if (code != '%')
            {
                if (position >= text.Length || text[position] != code)
                {
                    return false;
                }

                position++;
                continue;
            }

            code = format[index];
            index++;
            if (code == '-')
            {
                code = format[index];
                index++;
            }

            var field = Field(code, index, end);
            var match = At(field, text, position);
            if (match == 0)
            {
                return false;
            }

            position += match;
        }

        return true;
    }

    /// <summary>Disambiguates a compact year followed by another field in this segment.</summary>
    /// <param name="code">Calendar directive.</param>
    /// <param name="index">Next format character.</param>
    /// <param name="end">Segment boundary.</param>
    /// <returns>Lexical field matcher.</returns>
    private Regex Field(char code, int index, int end) =>
        code is 'Y' or 'G' && index < end && format[index] == '%' ? CompactYear : Fields[code];
}
