// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Decodes the text form of deletion vector identifiers and inline bitmaps.</summary>
internal static class DeltaBase85
{
    /// <summary>Characters in value order.</summary>
    private const string Alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ.-:+=^!/*?&<>()[]{}@%$#";

    /// <summary>Characters of one encoded word.</summary>
    private const int EncodedWord = 5;

    /// <summary>Decodes whole 32-bit big-endian words.</summary>
    /// <param name="text">Encoded text.</param>
    /// <returns>The decoded bytes.</returns>
    /// <exception cref="FormatException">The text has an invalid length, character or word.</exception>
    internal static byte[] Decode(ReadOnlySpan<char> text)
    {
        if (text.Length % EncodedWord != 0)
        {
            throw new FormatException("Delta base-85 text must contain whole words.");
        }

        var result = new byte[text.Length / EncodedWord * sizeof(uint)];
        for (var offset = 0; offset < result.Length; offset += sizeof(uint))
        {
            long word = 0;
            foreach (var character in text.Slice(offset / sizeof(uint) * EncodedWord, EncodedWord))
            {
                var digit = Alphabet.IndexOf(character, StringComparison.Ordinal);
                word = digit < 0 ? long.MaxValue : (Math.Min(word, uint.MaxValue) * Alphabet.Length) + digit;
            }

            if (word > uint.MaxValue)
            {
                throw new FormatException("Delta base-85 text contains an invalid word.");
            }

            BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(offset), (uint)word);
        }

        return result;
    }
}
