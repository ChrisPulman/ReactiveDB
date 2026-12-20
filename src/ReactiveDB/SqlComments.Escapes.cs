// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Decodes escape strings without exposing delimiters to downstream parsers.</summary>
internal static partial class SqlComments
{
    /// <summary>Copies a single escape string.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="index">First character after the opening quote.</param>
    /// <param name="output">Canonical SQL.</param>
    /// <returns>Position of the closing quote.</returns>
    /// <exception cref="FormatException">Incomplete literal.</exception>
    private static int Escaped(string sql, int index, StringBuilder output)
    {
        for (; index < sql.Length; index++)
        {
            var value = sql[index];
            if (value == '\'')
            {
                if (index + 1 == sql.Length || sql[index + 1] != '\'')
                {
                    return index;
                }

                index++;
            }
            else if (value == '\\')
            {
                index++;
                var code = Decode(sql, ref index);
                if (code > char.MaxValue)
                {
                    _ = output.Append(char.ConvertFromUtf32(code));
                    continue;
                }

                value = (char)code;
            }

            if (value == '\'')
            {
                _ = output.Append(value);
            }

            _ = output.Append(value);
        }

        throw new FormatException("Unterminated escape string.");
    }

    /// <summary>Reads a backslash escape or a numeric code point.</summary>
    /// <param name="sql">Input text.</param>
    /// <param name="index">Escape letter, updated to the last consumed digit.</param>
    /// <returns>Decoded Unicode scalar.</returns>
    /// <exception cref="FormatException">Incomplete or invalid escape.</exception>
    private static int Decode(string sql, ref int index) => index == sql.Length ? throw new FormatException("Incomplete escape.") : sql[index] switch
    {
        'n' => '\n',
        't' => '\t',
        'r' => '\r',
        'b' => '\b',
        'f' => '\f',
        'x' or 'u' or 'U' => Hex(sql, ref index),
        >= '0' and <= '7' => Octal(sql, ref index),
        _ => sql[index],
    };

    /// <summary>Parses fixed-width hexadecimal escapes.</summary>
    /// <param name="sql">Input text.</param>
    /// <param name="index">Escape letter, advanced to the final digit.</param>
    /// <returns>Unicode scalar.</returns>
    /// <exception cref="FormatException">Invalid or incomplete code point.</exception>
    private static int Hex(string sql, ref int index)
    {
        const int byteWidth = 2;
        const int shortWidth = 4;
        const int longWidth = 8;
        var width = sql[index] switch { 'x' => byteWidth, 'u' => shortWidth, _ => longWidth };
        var tail = sql.AsSpan(index + 1);
        if (tail.Length < width || !int.TryParse(tail[..width], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code) || !Rune.IsValid(code))
        {
            throw new FormatException("Invalid hexadecimal SQL escape.");
        }

        index += width;
        return code;
    }

    /// <summary>Reads up to three octal digits.</summary>
    /// <param name="sql">Input text.</param>
    /// <param name="index">First octal digit, advanced to the last.</param>
    /// <returns>One octet.</returns>
    /// <exception cref="FormatException">Escape exceeds one octet.</exception>
    private static int Octal(string sql, ref int index)
    {
        const int remainingDigits = 2;
        const int radix = 8;
        var value = sql[index] - '0';
        for (var i = 0; i < remainingDigits && index + 1 < sql.Length && sql[index + 1] is >= '0' and <= '7'; i++)
        {
            index++;
            value = (value * radix) + (sql[index] - '0');
        }

        return value <= byte.MaxValue ? value : throw new FormatException("Octal escape exceeds one byte.");
    }
}
