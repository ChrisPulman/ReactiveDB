// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads and classifies whole Unicode characters, including those stored as two code units.</summary>
internal static class SqlCharacter
{
    /// <summary>Code units of a surrogate pair.</summary>
    private const int PairWidth = 2;

    /// <summary>Reads the character at a position. An unpaired surrogate is a character of its own.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="position">Position of the first code unit.</param>
    /// <returns>Unicode code point.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Read(string text, int position)
    {
        var value = text[position];
        return char.IsHighSurrogate(value) ? ReadPair(text, position) : value;
    }

    /// <summary>Counts the code units of a character.</summary>
    /// <param name="value">Unicode code point.</param>
    /// <returns>One or two.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Width(int value) => value > char.MaxValue ? PairWidth : 1;

    /// <summary>Advances past the character at a position, also when the position is the end of the text.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="position">Current position.</param>
    /// <returns>Position after the character.</returns>
    internal static int Next(string text, int position) => position < text.Length ? position + Width(Read(text, position)) : position + 1;

    /// <summary>Tests for a decimal digit.</summary>
    /// <param name="value">Unicode code point.</param>
    /// <returns>Whether the character is a digit.</returns>
    internal static bool IsDigit(int value) => CharUnicodeInfo.GetUnicodeCategory(value) == UnicodeCategory.DecimalDigitNumber;

    /// <summary>Tests for a letter, a decimal digit or an underscore.</summary>
    /// <param name="value">Unicode code point.</param>
    /// <returns>Whether the character belongs to a word.</returns>
    internal static bool IsWord(int value) => value == '_' || CharUnicodeInfo.GetUnicodeCategory(value) is <= UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber;

    /// <summary>Tests for white space, which exists only in the basic plane.</summary>
    /// <param name="value">Unicode code point.</param>
    /// <returns>Whether the character is white space.</returns>
    internal static bool IsSpace(int value) => value <= char.MaxValue && char.IsWhiteSpace((char)value);

    /// <summary>Converts to upper case without culture rules.</summary>
    /// <param name="value">Unicode code point.</param>
    /// <returns>Converted code point.</returns>
    internal static int Upper(int value) => value > char.MaxValue ? Rune.ToUpperInvariant(new(value)).Value : char.ToUpperInvariant((char)value);

    /// <summary>Converts to lower case without culture rules.</summary>
    /// <param name="value">Unicode code point.</param>
    /// <returns>Converted code point.</returns>
    internal static int Lower(int value) => value > char.MaxValue ? Rune.ToLowerInvariant(new(value)).Value : char.ToLowerInvariant((char)value);

    /// <summary>Combines a high surrogate with a following low surrogate.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="position">Position of the high surrogate.</param>
    /// <returns>Unicode code point, or the unpaired surrogate.</returns>
    private static int ReadPair(string text, int position) =>
        position + 1 < text.Length && char.IsLowSurrogate(text[position + 1]) ? char.ConvertToUtf32(text[position], text[position + 1]) : text[position];
}
