// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Reads common scalar tokens directly, preserving the full grammar for complex lexemes.</summary>
internal static class SqlScalarToken
{
    /// <summary>Length of a two-character operator.</summary>
    private const int Pair = 2;

    /// <summary>ASCII subset of the identifier character class.</summary>
    private static readonly SearchValues<char> Word = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>Reads one token from a trimmed expression suffix.</summary>
    /// <param name="text">Remaining input.</param>
    /// <returns>The first token or the empty string at end of input.</returns>
    internal static string Read(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return string.Empty;
        }

        if (char.IsAsciiDigit(text[0]))
        {
            var end = text.IndexOfAnyExceptInRange('0', '9');
            return end < 0 ? text.ToString() : Numeric(text, end);
        }

        if (Word.Contains(text[0]))
        {
            var end = text.IndexOfAnyExcept(Word);
            return end < 0 ? text.ToString() : Identifier(text, end);
        }

        return Operator(text);
    }

    /// <summary>Handles a leading unsigned integer run.</summary>
    /// <param name="text">Expression suffix.</param>
    /// <param name="end">First non-ASCII-digit position.</param>
    /// <returns>Numeric token.</returns>
    private static string Numeric(ReadOnlySpan<char> text, int end) =>
        text[end] is '.' or 'e' or 'E' || !char.IsAscii(text[end]) ? Match(text) : text[..end].ToString();

    /// <summary>Handles a simple identifier or defers qualified and Unicode identifiers.</summary>
    /// <param name="text">Expression suffix.</param>
    /// <param name="end">First non-word position.</param>
    /// <returns>Identifier token.</returns>
    private static string Identifier(ReadOnlySpan<char> text, int end) =>
        text[end] == '.' || !char.IsAscii(text[end]) ? Match(text) : text[..end].ToString();

    /// <summary>Reuses constants for common operations.</summary>
    /// <param name="text">Expression suffix.</param>
    /// <returns>Recognized token.</returns>
    private static string Operator(ReadOnlySpan<char> text) => text[0] switch
    {
        '<' when text.StartsWith("<<", StringComparison.Ordinal) => "<<",
        '>' when text.StartsWith(">>", StringComparison.Ordinal) => ">>",
        '-' when text.StartsWith(SqlGrammar.JsonArrow, StringComparison.Ordinal) =>
            text.StartsWith(SqlGrammar.TextArrow, StringComparison.Ordinal) ? SqlGrammar.TextArrow : SqlGrammar.JsonArrow,

        // An expanded element slot after a power operator also starts with the at sign.
        '^' when text.Length > 1 && text[1] == '@' && (text.Length == Pair || !char.IsAsciiDigit(text[Pair])) => "^@",
        '-' => "-",
        '+' => "+",
        '(' => "(",
        ')' => ")",
        ',' => ",",
        _ => Match(text),
    };

    /// <summary>Applies the shared bounded grammar for all other forms.</summary>
    /// <param name="text">Expression suffix.</param>
    /// <returns>Matched token.</returns>
    private static string Match(ReadOnlySpan<char> text)
    {
        var tokens = SqlGrammar.ScalarToken.EnumerateMatches(text);
        _ = tokens.MoveNext();
        return text[..tokens.Current.Length].ToString();
    }
}
