// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads inert defaults for columns absent from older SQLite records.</summary>
internal static class SqliteDdlDefault
{
    /// <summary>The prefix length of a blob literal.</summary>
    private const int BlobPrefixLength = 2;

    /// <summary>The number of wrapper characters in a blob literal.</summary>
    private const int BlobWrapperLength = 3;

    /// <summary>The exclusive upper bound of signed integers expressed as a real.</summary>
    private const double IntegerUpperBound = 9223372036854775808D;

    /// <summary>Reads a literal and applies the declared column affinity.</summary>
    /// <param name="sql">The default SQL, or null for an implicit null.</param>
    /// <param name="affinity">The column affinity.</param>
    /// <returns>The stored SQLite value.</returns>
    /// <exception cref="NotSupportedException">The default is not an inert literal.</exception>
    internal static object? Read(string? sql, SqliteAffinity affinity)
    {
        var value = sql is null ? null : ReadLiteral(Unwrap(sql.Trim()));
        return Apply(value, affinity);
    }

    /// <summary>Applies storage affinity to an already evaluated SQLite value.</summary>
    /// <param name="value">Evaluated value.</param>
    /// <param name="affinity">Column affinity.</param>
    /// <returns>Converted storage value.</returns>
    internal static object? Apply(object? value, SqliteAffinity affinity) => affinity switch
        {
            SqliteAffinity.Text => value switch
            {
                long integer => integer.ToString(CultureInfo.InvariantCulture),
                double real => FormatReal(real),
                _ => value,
            },
            SqliteAffinity.Integer or SqliteAffinity.Numeric or SqliteAffinity.Real => ApplyNumericAffinity(value, affinity),
            _ => value,
        };

    /// <summary>Reads a schema number without extending numeric coercion of stored strings.</summary>
    /// <param name="token">One numeric token with an optional leading sign.</param>
    /// <returns>A signed integer or real value.</returns>
    /// <exception cref="NotSupportedException">Invalid numeric syntax or hexadecimal overflow.</exception>
    internal static object ReadNumericLiteral(string token)
    {
        var start = token is ['+' or '-', ..] ? 1 : 0;
        var hexadecimal = token.AsSpan(start).StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        var separated = token.Contains('_');
        if ((hexadecimal || separated) && !SqliteDdlTokens.IsCompleteNumber(token, start))
        {
            throw new NotSupportedException("Only inert SQLite numeric literals are supported.");
        }

        var normalized = separated ? token.Replace("_", string.Empty, StringComparison.Ordinal) : token;
        return hexadecimal
            ? ReadHexadecimal(normalized.AsSpan(start), token[0] == '-') ?? throw new NotSupportedException("Invalid SQLite hexadecimal literal.")
            : ReadNumber(normalized) ?? throw new NotSupportedException("Only inert SQLite literal defaults are supported.");
    }

    /// <summary>Recognizes a blob literal wrapper.</summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether the token has a blob wrapper.</returns>
    internal static bool IsBlobToken(string token) =>
        token.Length >= BlobWrapperLength && (token[0] is 'x' or 'X') && token[1] == '\'' && token[^1] == '\'';

    /// <summary>Reads a blob literal.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The decoded bytes.</returns>
    /// <exception cref="NotSupportedException">The blob literal is malformed.</exception>
    internal static byte[] ReadBlob(string token)
    {
        try
        {
            return Convert.FromHexString(token.AsSpan(BlobPrefixLength, token.Length - BlobWrapperLength));
        }
        catch (FormatException exception)
        {
            throw new NotSupportedException("The SQLite blob literal is malformed.", exception);
        }
    }

    /// <summary>Parses a signed two's-complement literal, rejecting overflow before negation.</summary>
    /// <param name="magnitude">Unsigned token including its hexadecimal prefix.</param>
    /// <param name="negative">Whether to apply unary minus.</param>
    /// <returns>The signed SQLite word or null for invalid digits or overflow.</returns>
    internal static long? ReadHexadecimal(ReadOnlySpan<char> magnitude, bool negative)
    {
        if (!long.TryParse(magnitude["0x".Length..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex)
            || (negative && hex == long.MinValue))
        {
            return null;
        }

        return negative ? -hex : hex;
    }

    /// <summary>Removes enclosing pairs before the single-literal parser validates the entire remainder.</summary>
    /// <param name="sql">Trimmed default declaration.</param>
    /// <returns>One candidate literal, retaining any punctuation inside quoted values.</returns>
    private static string Unwrap(string sql)
    {
        if (!sql.StartsWith('('))
        {
            return sql;
        }

        var remaining = sql.AsSpan();
        while (remaining is ['(', .., ')'])
        {
            remaining = remaining[1..^1].Trim();
        }

        return remaining.ToString();
    }

    /// <summary>Reads a complete literal token.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The literal value.</returns>
    /// <exception cref="NotSupportedException">The token is not a supported literal.</exception>
    private static object? ReadLiteral(string token)
    {
        if (token.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (token.Equals("TRUE", StringComparison.OrdinalIgnoreCase))
        {
            return 1L;
        }

        if (token.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
        {
            return 0L;
        }

        if (token.StartsWith('\''))
        {
            return ReadText(token);
        }

        if (IsBlobToken(token))
        {
            return ReadBlob(token);
        }

        if (token.Length > 1 && token[0] is '+' or '-')
        {
            token = $"{token[..1]}{token[1..].TrimStart()}";
        }

        return ReadNumericLiteral(token);
    }

    /// <summary>Reads an escaped text literal.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The decoded text.</returns>
    /// <exception cref="NotSupportedException">The text literal is malformed.</exception>
    private static string ReadText(string token)
    {
        var builder = new StringBuilder();
        for (var index = 1; index < token.Length; index++)
        {
            if (token[index] != '\'')
            {
                _ = builder.Append(token[index]);
                continue;
            }

            if (index + 1 < token.Length && token[index + 1] == '\'')
            {
                _ = builder.Append('\'');
                index++;
                continue;
            }

            if (index == token.Length - 1)
            {
                return builder.ToString();
            }

            throw new NotSupportedException("The SQLite default must be a single literal.");
        }

        throw new NotSupportedException("The SQLite text default is unterminated.");
    }

    /// <summary>Applies numeric storage affinity.</summary>
    /// <param name="value">The value.</param>
    /// <param name="affinity">The affinity.</param>
    /// <returns>The converted value.</returns>
    private static object? ApplyNumericAffinity(object? value, SqliteAffinity affinity)
    {
        if (value is string text)
        {
            value = ReadNumber(text.Trim()) ?? value;
        }

        if (value is double real && double.IsInteger(real) && real >= long.MinValue && real < IntegerUpperBound)
        {
            value = (long)real;
        }

        if (affinity == SqliteAffinity.Real && value is long integer)
        {
            value = (double)integer;
        }

        return value;
    }

    /// <summary>Parses a decimal SQLite numeric token.</summary>
    /// <param name="token">The numeric token.</param>
    /// <returns>A numeric value, or null.</returns>
    private static object? ReadNumber(string token)
    {
        if (!IsNumericToken(token))
        {
            return null;
        }

        if (long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer))
        {
            return integer;
        }

        return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var real) ? real : null;
    }

    /// <summary>Checks the numeric character alphabet.</summary>
    /// <param name="token">The token.</param>
    /// <returns>Whether the token contains a digit and only numeric characters.</returns>
    private static bool IsNumericToken(string token)
    {
        var hasDigit = false;
        foreach (var character in token)
        {
            if (char.IsAsciiDigit(character))
            {
                hasDigit = true;
            }
            else if (character is not ('+' or '-' or '.' or 'e' or 'E'))
            {
                return false;
            }
        }

        return hasDigit;
    }

    /// <summary>Formats a real with its SQLite decimal marker.</summary>
    /// <param name="value">The real value.</param>
    /// <returns>Invariant numeric text.</returns>
    private static string FormatReal(double value)
    {
        var text = value.ToString("G15", CultureInfo.InvariantCulture);
        return text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal) ? text : $"{text}.0";
    }
}
