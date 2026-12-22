// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes raw LZ4 blocks into a bounded destination.</summary>
internal static class RawLz4
{
    /// <summary>Length nibble maximum.</summary>
    private const int LengthMask = 15;

    /// <summary>Extension maximum.</summary>
    private const int ExtensionMaximum = 255;

    /// <summary>Minimum match length and nibble shift.</summary>
    private const int MinimumMatch = 4;

    /// <summary>Offset byte width.</summary>
    private const int OffsetBytes = 2;

    /// <summary>Decodes one raw block within a bounded destination.</summary>
    /// <param name="compressed">Raw bytes.</param>
    /// <param name="output">Output destination.</param>
    /// <returns>Decoded byte count.</returns>
    /// <exception cref="FormatException">Invalid compressed block.</exception>
    internal static int Decode(ReadOnlySpan<byte> compressed, Span<byte> output)
    {
        var expectedLength = output.Length;
        var input = 0;
        var written = 0;
        while (input < compressed.Length)
        {
            var token = compressed[input];
            input++;
            var literals = ReadLength(compressed, ref input, token >> MinimumMatch, expectedLength - written);
            if (literals > compressed.Length - input)
            {
                throw new FormatException("Truncated LZ4 literals.");
            }

            compressed.Slice(input, literals).CopyTo(output[written..]);
            input += literals;
            written += literals;
            if (input == compressed.Length)
            {
                return written;
            }

            if (compressed.Length - input < OffsetBytes)
            {
                throw new FormatException("Truncated LZ4 offset.");
            }

            var distance = compressed[input] | (compressed[input + 1] << 8);
            input += OffsetBytes;
            if (distance == 0 || distance > written)
            {
                throw new FormatException("Invalid LZ4 offset.");
            }

            var match = ReadLength(compressed, ref input, token & LengthMask, expectedLength - written - MinimumMatch) + MinimumMatch;
            RawMatch.Copy(output, written, distance, match);
            written += match;
        }

        throw new FormatException("Missing LZ4 final sequence.");
    }

    /// <summary>Reads an extended length without exceeding its bound.</summary>
    /// <param name="data">Block bytes.</param>
    /// <param name="position">Input cursor.</param>
    /// <param name="length">Token length.</param>
    /// <param name="bound">Maximum length.</param>
    /// <returns>Length.</returns>
    /// <exception cref="FormatException">Invalid length.</exception>
    private static int ReadLength(ReadOnlySpan<byte> data, ref int position, int length, int bound)
    {
        if (length == LengthMask)
        {
            byte extension;
            do
            {
                if (position == data.Length)
                {
                    throw new FormatException("Truncated LZ4 length.");
                }

                extension = data[position];
                position++;
                if (extension > bound - length)
                {
                    throw new FormatException("LZ4 length exceeds output bound.");
                }

                length += extension;
            }
            while (extension == ExtensionMaximum);
        }

        if (length > bound)
        {
            throw new FormatException("LZ4 length exceeds output bound.");
        }

        return length;
    }
}
