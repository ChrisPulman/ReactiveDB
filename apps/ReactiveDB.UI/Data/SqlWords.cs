// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Enumerates unquoted words and separators in SQL, skipping comments and quoted text.</summary>
/// <param name="sql">Source text.</param>
/// <param name="symbol">One more character reported as a token of its own, or a semicolon for none.</param>
internal ref struct SqlWords(ReadOnlySpan<char> sql, char symbol = ';')
{
    /// <summary>Source text.</summary>
    private readonly ReadOnlySpan<char> _sql = sql;

    /// <summary>Additional separator.</summary>
    private readonly char _symbol = symbol;

    /// <summary>Next unread position.</summary>
    private int _position;

    /// <summary>Gets the current word, or a one-character separator.</summary>
    internal ReadOnlySpan<char> Current { get; private set; }

    /// <summary>Gets the offset of the current word.</summary>
    internal int Start { get; private set; }

    /// <summary>Gets the parenthesis nesting around the current word.</summary>
    internal int Depth { get; private set; }

    /// <summary>Advances to the next word or statement separator.</summary>
    /// <returns>Whether a token was found.</returns>
    internal bool MoveNext()
    {
        while (_position < _sql.Length)
        {
            var character = _sql[_position];
            if (IsWord(character))
            {
                Take(WordLength());
                return true;
            }

            if (character is ';' || character == _symbol)
            {
                Take(1);
                return true;
            }

            Skip(character);
        }

        return false;
    }

    /// <summary>Recognizes identifier characters.</summary>
    /// <param name="character">Input character.</param>
    /// <returns>Whether it belongs to a word.</returns>
    private static bool IsWord(char character) => char.IsLetterOrDigit(character) || character is '_';

    /// <summary>Publishes a token.</summary>
    /// <param name="length">Token length.</param>
    private void Take(int length)
    {
        Start = _position;
        Current = _sql.Slice(_position, length);
        _position += length;
    }

    /// <summary>Measures the word at the current position.</summary>
    /// <returns>Its length.</returns>
    private readonly int WordLength()
    {
        var end = _position + 1;
        while (end < _sql.Length && IsWord(_sql[end]))
        {
            end++;
        }

        return end - _position;
    }

    /// <summary>Skips a comment, quoted region or single symbol.</summary>
    /// <param name="character">Character at the current position.</param>
    private void Skip(char character)
    {
        var rest = _sql[_position..];
        if (character is '\'' or '"' or '`')
        {
            SkipPast(1, character);
        }
        else if (rest.StartsWith("--", StringComparison.Ordinal))
        {
            SkipPast(1, '\n');
        }
        else if (rest.StartsWith("/*", StringComparison.Ordinal))
        {
            var end = rest["/*".Length..].IndexOf("*/", StringComparison.Ordinal);
            _position = end < 0 ? _sql.Length : _position + end + "/**/".Length;
        }
        else
        {
            Depth += character switch { '(' => 1, ')' => -1, _ => 0 };
            _position++;
        }
    }

    /// <summary>Moves beyond the next terminator. A doubled quote starts another quoted region.</summary>
    /// <param name="offset">Characters to ignore first.</param>
    /// <param name="terminator">Closing character.</param>
    private void SkipPast(int offset, char terminator)
    {
        var end = _sql[(_position + offset)..].IndexOf(terminator);
        _position = end < 0 ? _sql.Length : _position + offset + end + 1;
    }
}
