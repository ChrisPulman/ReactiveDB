// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Text;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Finds escapes that are valid JSON syntax but do not form Unicode text.</summary>
internal static class JsonSurrogates
{
    /// <summary>Start of every surrogate escape.</summary>
    private const string Escape = "\\ud";

    /// <summary>Start of the message.</summary>
    private const string Message = "Invalid Unicode surrogate escape in a JSON string";

    /// <summary>Length of an escape such as \u0041.</summary>
    private const int EscapeLength = 6;

    /// <summary>Offset of the hexadecimal digits in an escape.</summary>
    private const int DigitsOffset = 2;

    /// <summary>Checks the names and strings of a SQL value.</summary>
    /// <param name="json">JSON text.</param>
    /// <exception cref="FormatException">The text has a surrogate escape without its other half.</exception>
    /// <exception cref="JsonException">The text is malformed.</exception>
    internal static void Validate(string json)
    {
        // Every surrogate escape starts so. Most documents have none, and are not read twice.
        if (!json.Contains(Escape, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(json);
        var (start, index) = Find(bytes);
        if (index >= 0)
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{Message} (character {Encoding.UTF8.GetCharCount(bytes.AsSpan(0, start + index)) + 1})."));
        }
    }

    /// <summary>Checks the names and strings of a complete value.</summary>
    /// <param name="value">One JSON value in UTF-8.</param>
    /// <param name="position">Position of the value in the input.</param>
    /// <param name="maximumDepth">Safety bound for the token reader.</param>
    /// <exception cref="JsonException">The value is malformed or has a surrogate escape without its other half.</exception>
    internal static void Validate(ReadOnlySpan<byte> value, long position, int maximumDepth = JsonReadLimits.DefaultDepth)
    {
        var (start, index) = Find(value, maximumDepth);
        if (index >= 0)
        {
            throw new JsonException(string.Create(CultureInfo.InvariantCulture, $"{Message} (byte offset {position + start + index})."));
        }
    }

    /// <summary>Finds the first surrogate without its other half in a value.</summary>
    /// <param name="value">One JSON value in UTF-8.</param>
    /// <param name="maximumDepth">Safety bound for the token reader.</param>
    /// <returns>Position of the string and of the escape in it, or minus one for the escape.</returns>
    /// <exception cref="JsonException">The value is malformed.</exception>
    private static (int Start, int Index) Find(ReadOnlySpan<byte> value, int maximumDepth = JsonReadLimits.DefaultDepth)
    {
        var reader = new Utf8JsonReader(value, new JsonReaderOptions { MaxDepth = maximumDepth });
        while (reader.Read())
        {
            if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName) || !reader.ValueIsEscaped)
            {
                continue;
            }

            var index = FindEscape(reader.ValueSpan);
            if (index >= 0)
            {
                return ((int)reader.TokenStartIndex + 1, index);
            }
        }

        return (0, -1);
    }

    /// <summary>Finds the first surrogate without its other half.</summary>
    /// <param name="text">Escaped text without its quotes, already checked by the JSON reader.</param>
    /// <returns>Position of the escape, or minus one.</returns>
    private static int FindEscape(ReadOnlySpan<byte> text)
    {
        var index = 0;
        while (index < text.Length)
        {
            if (text[index] != '\\')
            {
                index++;
                continue;
            }

            if (text[index + 1] != 'u')
            {
                index += DigitsOffset;
                continue;
            }

            var unit = Unit(text[index..]);
            if (char.IsSurrogate(unit))
            {
                var next = text[(index + EscapeLength)..];
                if (!next.StartsWith("\\u"u8) || !char.IsSurrogatePair(unit, Unit(next)))
                {
                    return index;
                }

                index += EscapeLength;
            }

            index += EscapeLength;
        }

        return -1;
    }

    /// <summary>Reads the code unit of an escape.</summary>
    /// <param name="escape">Text that starts with an escape.</param>
    /// <returns>UTF-16 code unit.</returns>
    private static char Unit(ReadOnlySpan<byte> escape)
    {
        _ = Utf8Parser.TryParse(escape[DigitsOffset..EscapeLength], out ushort unit, out _, 'x');
        return (char)unit;
    }
}
