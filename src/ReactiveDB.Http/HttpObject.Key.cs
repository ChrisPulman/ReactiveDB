// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Validates and decodes object keys returned by a listing.</summary>
public sealed partial class HttpObject
{
    /// <summary>Maximum UTF-8 bytes in a decoded object key.</summary>
    private const int MaximumKeyBytes = 1024;

    /// <summary>Maximum encoded characters used for one escaped byte.</summary>
    private const int EscapedByteLength = 3;

    /// <summary>Bit count in one hexadecimal digit.</summary>
    private const int HexDigitBits = 4;

    /// <summary>Value of the first alphabetic hexadecimal digit.</summary>
    private const int HexLetterValue = 10;

    /// <summary>UTF-8 codec that rejects malformed input.</summary>
    private static readonly UTF8Encoding StrictKeyUtf8 = new(false, true);

    /// <summary>Decodes a bounded listing key without treating plus as space.</summary>
    /// <param name="value">Key text from the XML page.</param>
    /// <param name="encoded">Whether percent escapes denote UTF-8 bytes.</param>
    /// <returns>The decoded key without Unicode normalization.</returns>
    /// <exception cref="InvalidDataException">The key or its encoding is invalid.</exception>
    private static string DecodeKey(string value, bool encoded)
    {
        var maximumLength = encoded ? MaximumKeyBytes * EscapedByteLength : MaximumKeyBytes;
        if (string.IsNullOrEmpty(value) || value.Length > maximumLength)
        {
            throw new InvalidDataException(Failure);
        }

        if (!encoded || !value.Contains('%'))
        {
            if (StrictKeyUtf8.GetByteCount(value) > MaximumKeyBytes)
            {
                throw new InvalidDataException(Failure);
            }

            return value;
        }

        Span<byte> bytes = stackalloc byte[MaximumKeyBytes];
        var count = DecodeKeyBytes(value.AsSpan(), bytes);
        try
        {
            return StrictKeyUtf8.GetString(bytes[..count]);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Combines escaped bytes and literal Unicode into a bounded UTF-8 buffer.</summary>
    /// <param name="text">Encoded key text.</param>
    /// <param name="destination">Maximum-size output buffer.</param>
    /// <returns>The number of written bytes.</returns>
    /// <exception cref="InvalidDataException">The encoding or size is invalid.</exception>
    private static int DecodeKeyBytes(ReadOnlySpan<char> text, Span<byte> destination)
    {
        var written = 0;
        while (!text.IsEmpty)
        {
            if (text[0] == '%')
            {
                if (text.Length < EscapedByteLength || written == destination.Length)
                {
                    throw new InvalidDataException(Failure);
                }

                var high = HexDigit(text[1]);
                var low = HexDigit(text[EscapedByteLength - 1]);
                if (high < 0 || low < 0)
                {
                    throw new InvalidDataException(Failure);
                }

                destination[written] = (byte)((high << HexDigitBits) | low);
                written++;
                text = text[EscapedByteLength..];
                continue;
            }

            _ = Rune.DecodeFromUtf16(text, out var rune, out var consumed);
            if (rune.Utf8SequenceLength > destination.Length - written)
            {
                throw new InvalidDataException(Failure);
            }

            written += rune.EncodeToUtf8(destination[written..]);
            text = text[consumed..];
        }

        return written;
    }

    /// <summary>Converts an ASCII hexadecimal digit to its numeric value.</summary>
    /// <param name="value">Candidate character.</param>
    /// <returns>The digit value or minus one for an invalid character.</returns>
    private static int HexDigit(char value) => value switch
    {
        >= '0' and <= '9' => value - '0',
        >= 'A' and <= 'F' => value - 'A' + HexLetterValue,
        >= 'a' and <= 'f' => value - 'a' + HexLetterValue,
        _ => -1,
    };
}
