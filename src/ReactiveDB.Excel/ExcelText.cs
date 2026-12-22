// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Xml;

namespace ReactiveDB;

/// <summary>Encodes and decodes spreadsheet text without interpreting literal escape sequences.</summary>
internal static class ExcelText
{
    /// <summary>Width of a spreadsheet escape including both underscores.</summary>
    private const int EscapeLength = 7;

    /// <summary>Appends validated spreadsheet text as XML character content.</summary>
    /// <param name="buffer">The destination buffer.</param>
    /// <param name="text">The cell text.</param>
    /// <exception cref="ArgumentException">The text exceeds the cell limit.</exception>
    internal static void Append(StringBuilder buffer, string text)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 32_767)
        {
            throw new ArgumentException("Cell text cannot exceed 32767 UTF-16 code units.", nameof(text));
        }

        _ = XmlConvert.VerifyXmlChars(text);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == '_' && TryReadEscape(text, index, out _))
            {
                _ = buffer.Append("_x005F_");
                continue;
            }

            _ = character switch
            {
                '&' => buffer.Append("&amp;"),
                '<' => buffer.Append("&lt;"),
                '>' => buffer.Append("&gt;"),
                '\r' => buffer.Append("&#13;"),
                _ => buffer.Append(character),
            };
        }
    }

    /// <summary>Decodes spreadsheet escape sequences in a single pass.</summary>
    /// <param name="text">The XML-decoded cell text.</param>
    /// <returns>The decoded text, or the original string when no escapes occur.</returns>
    internal static string Decode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var first = text.IndexOf("_x", StringComparison.Ordinal);
        if (first < 0)
        {
            return text;
        }

        StringBuilder? buffer = null;
        for (var index = first; index < text.Length; index++)
        {
            if (TryReadEscape(text, index, out var character))
            {
                if (buffer is null)
                {
                    buffer = new(text.Length);
                    _ = buffer.Append(text, 0, index);
                }

                _ = buffer.Append(character);
                index += EscapeLength - 1;
            }
            else
            {
                buffer?.Append(text[index]);
            }
        }

        return buffer?.ToString() ?? text;
    }

    /// <summary>Reads one complete OOXML escape at the supplied offset.</summary>
    /// <param name="text">The source text.</param>
    /// <param name="index">The potential escape offset.</param>
    /// <param name="character">The decoded UTF-16 code unit.</param>
    /// <returns>Whether a complete escape was found.</returns>
    private static bool TryReadEscape(string text, int index, out char character)
    {
        character = default;
        if (text.Length - index < EscapeLength || text[index] != '_' || text[index + 1] != 'x' || text[index + EscapeLength - 1] != '_')
        {
            return false;
        }

        const int prefix = 2;
        const int digits = 4;
        var valid = ushort.TryParse(text.AsSpan(index + prefix, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value);
        character = (char)value;
        return valid;
    }
}
