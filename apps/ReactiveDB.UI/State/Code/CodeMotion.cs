// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.State.Code;

/// <summary>Finds the next place for the caret.</summary>
internal static class CodeMotion
{
    /// <summary>Characters read before the caret to find combined characters.</summary>
    private const int Lookback = 32;

    /// <summary>First character that can be combined with others.</summary>
    private const char FirstCombining = '\u0300';

    /// <summary>Moves by one visible character.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Present place.</param>
    /// <param name="forward">Whether to move towards the end.</param>
    /// <returns>The next place, which can be in another line.</returns>
    internal static CodePosition Character(CodeText text, CodePosition position, bool forward)
    {
        var line = text[position.Line];
        if (forward)
        {
            return position.Column == line.Length
                ? NextLine(text, position)
                : position with { Column = position.Column + StringInfo.GetNextTextElementLength(line, position.Column) };
        }

        return position.Column == 0 ? PreviousLine(text, position) : position with { Column = Before(line, position.Column) };
    }

    /// <summary>Moves by one word.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Present place.</param>
    /// <param name="forward">Whether to move towards the end.</param>
    /// <returns>The start of the next or previous word, or the end of a line.</returns>
    internal static CodePosition Word(CodeText text, CodePosition position, bool forward)
    {
        var line = text[position.Line];
        var column = position.Column;
        if (forward)
        {
            if (column == line.Length)
            {
                return NextLine(text, position);
            }

            column = EndOfWord(line, column);
            while (column < line.Length && char.IsWhiteSpace(line[column]))
            {
                column++;
            }

            return position with { Column = column };
        }

        while (column > 0 && char.IsWhiteSpace(line[column - 1]))
        {
            column--;
        }

        return column == 0 ? PreviousLine(text, position) : position with { Column = StartOfWord(line, column) };
    }

    /// <summary>Selects the word at a place.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Place inside of the word or directly after it.</param>
    /// <returns>The word, or the connected symbols or blanks.</returns>
    internal static CodeRange WordAt(CodeText text, CodePosition position)
    {
        var line = text[position.Line];
        var column = position.Column;
        var isAfter = column > 0 && (column == line.Length || (!IsWord(line[column]) && IsWord(line[column - 1])));
        var start = isAfter ? StartOfWord(line, column) : StartOfRun(line, column);
        return new(position with { Column = start }, position with { Column = line.Length == 0 ? 0 : EndOfWord(line, isAfter ? start : column) });
    }

    /// <summary>Moves to the first visible character of a line, or to its start when the caret is already there.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Present place.</param>
    /// <returns>The place.</returns>
    internal static CodePosition LineStart(CodeText text, CodePosition position)
    {
        var indent = Indent(text[position.Line]);
        return position with { Column = position.Column == indent ? 0 : indent };
    }

    /// <summary>Counts the blanks at the start of a line.</summary>
    /// <param name="line">Line.</param>
    /// <returns>Number of characters.</returns>
    internal static int Indent(string line)
    {
        var column = 0;
        while (column < line.Length && char.IsWhiteSpace(line[column]))
        {
            column++;
        }

        return column;
    }

    /// <summary>Reports whether a character belongs to a word.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether it is a letter, a digit or an underscore.</returns>
    internal static bool IsWord(char character) =>
        char.IsLetterOrDigit(character) || character is '_' || char.IsSurrogate(character) || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark;

    /// <summary>Finds the start of the visible character before a column.</summary>
    /// <param name="line">Line.</param>
    /// <param name="column">Column after the character.</param>
    /// <returns>The column.</returns>
    private static int Before(string line, int column)
    {
        if (line[column - 1] < FirstCombining)
        {
            return column - 1;
        }

        var start = Math.Max(0, column - Lookback);
        while (start > 0 && start < column - 1 && line[start] >= FirstCombining)
        {
            start++;
        }

        while (true)
        {
            var next = start + StringInfo.GetNextTextElementLength(line, start);
            if (next >= column)
            {
                return start;
            }

            start = next;
        }
    }

    /// <summary>Gets the start of the next line.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Present place.</param>
    /// <returns>The place, or the same one in the last line.</returns>
    private static CodePosition NextLine(CodeText text, CodePosition position) => position.Line + 1 < text.Count ? new(position.Line + 1, 0) : position;

    /// <summary>Gets the end of the previous line.</summary>
    /// <param name="text">Text.</param>
    /// <param name="position">Present place.</param>
    /// <returns>The place, or the start of the text.</returns>
    private static CodePosition PreviousLine(CodeText text, CodePosition position) => position.Line > 0 ? new(position.Line - 1, text[position.Line - 1].Length) : default;

    /// <summary>Finds the end of the word, symbols or blanks at a column.</summary>
    /// <param name="line">Line.</param>
    /// <param name="column">Column of a character.</param>
    /// <returns>The column after the last character of the same kind.</returns>
    private static int EndOfWord(string line, int column)
    {
        var kind = Kind(line[column]);
        while (column < line.Length && Kind(line[column]) == kind)
        {
            column++;
        }

        return column;
    }

    /// <summary>Finds the start of the word, symbols or blanks before a column.</summary>
    /// <param name="line">Line.</param>
    /// <param name="column">Column after a character.</param>
    /// <returns>The column of the first character of the same kind.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int StartOfWord(string line, int column) => StartOfRun(line, column - 1);

    /// <summary>Finds the start of the word, symbols or blanks at a column.</summary>
    /// <param name="line">Line.</param>
    /// <param name="column">Column of a character.</param>
    /// <returns>The column of the first character of the same kind.</returns>
    private static int StartOfRun(string line, int column)
    {
        if (line.Length == 0)
        {
            return 0;
        }

        var kind = Kind(line[column]);
        while (column > 0 && Kind(line[column - 1]) == kind)
        {
            column--;
        }

        return column;
    }

    /// <summary>Groups characters that are passed together.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Zero for blanks, one for words and two for symbols.</returns>
    private static int Kind(char character)
    {
        const int symbol = 2;
        if (char.IsWhiteSpace(character))
        {
            return 0;
        }

        return IsWord(character) ? 1 : symbol;
    }
}
