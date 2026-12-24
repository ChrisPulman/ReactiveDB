// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;
using System.Text;

namespace ReactiveDB;

/// <summary>Lexes SQLite schema declarations while retaining raw quoted text.</summary>
internal static class SqliteDdlTokens
{
    /// <summary>The maximum number of declaration tokens.</summary>
    private const int MaximumTokens = 65_536;

    /// <summary>The width of a comment delimiter.</summary>
    private const int CommentWidth = 2;

    /// <summary>The invalid identifier diagnostic.</summary>
    private const string InvalidIdentifier = "Invalid SQLite identifier.";

    /// <summary>Splits a declaration into raw tokens.</summary>
    /// <param name="sql">The declaration.</param>
    /// <returns>Tokens excluding comments and whitespace.</returns>
    /// <exception cref="InvalidDataException">The schema token is malformed or exceeds the token limit.</exception>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    internal static string[] Tokenize(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var tokens = new List<string>();
        var index = 0;
        while (index < sql.Length)
        {
            if (SkipTrivia(sql, ref index))
            {
                continue;
            }

            var start = index;
            index = TokenEnd(sql, index);
            if (tokens.Count == MaximumTokens)
            {
                throw new InvalidDataException("SQLite schema token limit exceeded.");
            }

            tokens.Add(sql[start..index]);
        }

        return tokens.ToArray();
    }

    /// <summary>Decodes a single identifier token.</summary>
    /// <param name="token">The raw token.</param>
    /// <returns>The nonempty decoded identifier.</returns>
    /// <exception cref="InvalidDataException">The schema token is malformed or exceeds the token limit.</exception>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    internal static string Identifier(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (token.Length == 0 || token.Contains('\0'))
        {
            throw new InvalidDataException(InvalidIdentifier);
        }

        if (IsQuote(token[0]))
        {
            return DecodeQuotedIdentifier(token);
        }

        if (!IsIdentifierStart(token[0]))
        {
            throw new InvalidDataException(InvalidIdentifier);
        }

        foreach (var value in token)
        {
            if (!IsIdentifierPart(value))
            {
                throw new InvalidDataException(InvalidIdentifier);
            }
        }

        return token;
    }

    /// <summary>Validates one unsigned numeric token without accepting trailing SQL.</summary>
    /// <param name="sql">Signed or unsigned literal.</param>
    /// <param name="start">Offset after the optional sign.</param>
    /// <returns>Whether the numeric token consumes all remaining characters.</returns>
    internal static bool IsCompleteNumber(string sql, int start) =>
        start < sql.Length && IsNumberStart(sql, start) && NumberEnd(sql, start) == sql.Length;

    /// <summary>Decodes a delimited identifier.</summary>
    /// <param name="token">The raw identifier.</param>
    /// <returns>The decoded identifier.</returns>
    /// <exception cref="InvalidDataException">The schema token is malformed or exceeds the token limit.</exception>
    private static string DecodeQuotedIdentifier(string token)
    {
        if (QuotedEnd(token, 0) != token.Length)
        {
            throw new InvalidDataException(InvalidIdentifier);
        }

        var closing = ClosingQuote(token[0]);
        var decoded = new StringBuilder();
        for (var index = 1; index < token.Length - 1; index++)
        {
            _ = decoded.Append(token[index]);
            if (token[index] == closing && index + 1 < token.Length - 1 && token[index + 1] == closing)
            {
                index++;
            }
        }

        if (decoded.Length == 0)
        {
            throw new InvalidDataException(InvalidIdentifier);
        }

        return decoded.ToString();
    }

    /// <summary>Consumes whitespace or one comment.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The current position.</param>
    /// <returns>Whether trivia was consumed.</returns>
    private static bool SkipTrivia(string sql, ref int index)
    {
        if (char.IsWhiteSpace(sql[index]))
        {
            index++;
            return true;
        }

        if (index + 1 >= sql.Length)
        {
            return false;
        }

        if (sql[index] == '-' && sql[index + 1] == '-')
        {
            index = LineCommentEnd(sql, index + CommentWidth);
            return true;
        }

        if (sql[index] == '/' && sql[index + 1] == '*')
        {
            index = BlockCommentEnd(sql, index + CommentWidth);
            return true;
        }

        return false;
    }

    /// <summary>Finds the end of a line comment.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The comment body position.</param>
    /// <returns>The first position after the body.</returns>
    private static int LineCommentEnd(string sql, int index)
    {
        while (index < sql.Length && sql[index] is not '\r' and not '\n')
        {
            index++;
        }

        return index;
    }

    /// <summary>Finds the end of a block comment.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The comment body position.</param>
    /// <returns>The position after the delimiter.</returns>
    /// <exception cref="InvalidDataException">The schema token is malformed or exceeds the token limit.</exception>
    private static int BlockCommentEnd(string sql, int index)
    {
        while (index + 1 < sql.Length)
        {
            if (sql[index] == '*' && sql[index + 1] == '/')
            {
                return index + CommentWidth;
            }

            index++;
        }

        throw new InvalidDataException("Unterminated SQLite schema comment.");
    }

    /// <summary>Finds a token boundary.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The token start.</param>
    /// <returns>The token end.</returns>
    private static int TokenEnd(string sql, int index)
    {
        var current = sql[index];
        if (sql.AsSpan(index) is ['|', '|', ..] or ['<', '<', ..] or ['>', '>', ..])
        {
            return index + "||".Length;
        }

        if (sql.AsSpan(index).StartsWith("x'", StringComparison.OrdinalIgnoreCase))
        {
            return QuotedEnd(sql, index + 1);
        }

        if (IsQuote(current))
        {
            return QuotedEnd(sql, index);
        }

        if (IsNumberStart(sql, index))
        {
            return NumberEnd(sql, index);
        }

        if (!IsIdentifierStart(current))
        {
            return index + 1;
        }

        index++;
        while (index < sql.Length && IsIdentifierPart(sql[index]))
        {
            index++;
        }

        return index;
    }

    /// <summary>Determines whether a numeric token starts here.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The position.</param>
    /// <returns>Whether a number starts here.</returns>
    private static bool IsNumberStart(string sql, int index) =>
        char.IsAsciiDigit(sql[index]) || (sql[index] == '.' && index + 1 < sql.Length && char.IsAsciiDigit(sql[index + 1]));

    /// <summary>Consumes a hexadecimal integer or decimal number with an optional exponent.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The number start.</param>
    /// <returns>The number end.</returns>
    private static int NumberEnd(string sql, int index)
    {
        if (sql.AsSpan(index) is ['0', 'x' or 'X', ..])
        {
            return DigitsEnd(sql, index + "0x".Length, true);
        }

        index = DigitsEnd(sql, index);
        if (index < sql.Length && sql[index] == '.')
        {
            index = DigitsEnd(sql, index + 1);
        }

        return index < sql.Length && sql[index] is 'e' or 'E' ? ExponentEnd(sql, index) : index;
    }

    /// <summary>Consumes a valid exponent or leaves its marker untouched.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The exponent marker.</param>
    /// <returns>The exponent end or original position.</returns>
    private static int ExponentEnd(string sql, int index)
    {
        var exponent = index + 1;
        if (exponent < sql.Length && sql[exponent] is '+' or '-')
        {
            exponent++;
        }

        var end = DigitsEnd(sql, exponent);
        return end == exponent ? index : end;
    }

    /// <summary>Consumes digits and single digit separators within a numeric literal.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">Start of the digit sequence.</param>
    /// <param name="hex">Whether hexadecimal digits are allowed.</param>
    /// <returns>Position following the last valid digit.</returns>
    private static int DigitsEnd(string sql, int index, bool hex = false)
    {
        var cursor = index;
        while (cursor < sql.Length)
        {
            var next = sql[cursor] == '_' && cursor > index ? cursor + 1 : cursor;
            if (next == sql.Length || !(hex ? char.IsAsciiHexDigit(sql[next]) : char.IsAsciiDigit(sql[next])))
            {
                break;
            }

            cursor = next + 1;
        }

        return cursor;
    }

    /// <summary>Consumes a quoted token and doubled closing delimiters.</summary>
    /// <param name="sql">The declaration.</param>
    /// <param name="index">The opening delimiter position.</param>
    /// <returns>The position after the closing delimiter.</returns>
    /// <exception cref="InvalidDataException">The schema token is malformed or exceeds the token limit.</exception>
    private static int QuotedEnd(string sql, int index)
    {
        var closing = ClosingQuote(sql[index]);
        index++;
        while (index < sql.Length)
        {
            var current = sql[index];
            index++;
            if (current != closing)
            {
                continue;
            }

            if (index < sql.Length && sql[index] == closing)
            {
                index++;
                continue;
            }

            return index;
        }

        throw new InvalidDataException("Unterminated SQLite schema quote.");
    }

    /// <summary>Gets the matching closing delimiter.</summary>
    /// <param name="opening">The opening delimiter.</param>
    /// <returns>The closing delimiter.</returns>
    private static char ClosingQuote(char opening) => opening == '[' ? ']' : opening;

    /// <summary>Recognizes quote delimiters.</summary>
    /// <param name="value">The character.</param>
    /// <returns>Whether the character starts a quote.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsQuote(char value) => "'\"\u0060[".Contains(value);

    /// <summary>Recognizes identifier initial characters.</summary>
    /// <param name="value">The character.</param>
    /// <returns>Whether the character can start an identifier.</returns>
    private static bool IsIdentifierStart(char value) => char.IsLetter(value) || value == '_' || value >= '\u0080';

    /// <summary>Recognizes identifier continuation characters.</summary>
    /// <param name="value">The character.</param>
    /// <returns>Whether the character can continue an identifier.</returns>
    private static bool IsIdentifierPart(char value) => IsIdentifierStart(value) || char.IsAsciiDigit(value) || value == '$';
}
