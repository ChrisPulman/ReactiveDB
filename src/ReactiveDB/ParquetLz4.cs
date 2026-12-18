// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounded raw LZ4 blocks for Parquet codec 7.</summary>
internal static class ParquetLz4
{
    /// <summary>Length nibble maximum.</summary>
    private const int LengthMask = 15;

    /// <summary>Extension maximum.</summary>
    private const int ExtensionMaximum = 255;

    /// <summary>Minimum match length and nibble shift.</summary>
    private const int MinimumMatch = 4;

    /// <summary>Offset byte width.</summary>
    private const int OffsetBytes = 2;

    /// <summary>Required final literal bytes.</summary>
    private const int FinalLiterals = 5;

    /// <summary>Minimum match start distance from the end.</summary>
    private const int MatchStartMargin = 12;

    /// <summary>Encodes a portable raw block.</summary>
    /// <param name="data">Source bytes.</param>
    /// <returns>Raw block.</returns>
    internal static byte[] Compress(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var output = new MemoryStream();
        var anchor = 0;
        var position = 1;
        while (position <= data.Length - MatchStartMargin)
        {
            if (!data.AsSpan(position, MinimumMatch).SequenceEqual(data.AsSpan(position - 1, MinimumMatch)))
            {
                position++;
                continue;
            }

            var end = position + MinimumMatch;
            while (end < data.Length - FinalLiterals && data[end] == data[end - 1])
            {
                end++;
            }

            var literals = position - anchor;
            var match = end - position - MinimumMatch;
            output.WriteByte((byte)((Math.Min(literals, LengthMask) << MinimumMatch) | Math.Min(match, LengthMask)));
            WriteLength(output, literals);
            output.Write(data.AsSpan(anchor, literals));
            output.WriteByte(1);
            output.WriteByte(0);
            WriteLength(output, match);
            position = end;
            anchor = end;
        }

        var tail = data.Length - anchor;
        output.WriteByte((byte)(Math.Min(tail, LengthMask) << MinimumMatch));
        WriteLength(output, tail);
        output.Write(data.AsSpan(anchor));
        return output.ToArray();
    }

    /// <summary>Decodes a block within its exact output bound.</summary>
    /// <param name="compressed">Raw block bytes.</param>
    /// <param name="expectedLength">Exact decoded length.</param>
    /// <returns>Decoded bytes.</returns>
    /// <exception cref="FormatException">Invalid raw block.</exception>
    internal static byte[] Decompress(byte[] compressed, int expectedLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedLength);
        return DecompressBounded(compressed, expectedLength, true);
    }

    /// <summary>Decodes one raw block within a bounded destination.</summary>
    /// <param name="compressed">Raw bytes.</param>
    /// <param name="expectedLength">Output bound.</param>
    /// <param name="exact">Whether the bound must be filled.</param>
    /// <returns>Decoded bytes.</returns>
    /// <exception cref="FormatException">Invalid compressed block.</exception>
    internal static byte[] DecompressBounded(byte[] compressed, int expectedLength, bool exact)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedLength);
        var output = new byte[expectedLength];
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

            compressed.AsSpan(input, literals).CopyTo(output.AsSpan(written));
            input += literals;
            written += literals;
            if (input == compressed.Length)
            {
                ValidateLength(written, expectedLength, exact);

                return output[..written];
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
            for (var index = 0; index < match; index++)
            {
                output[written] = output[written - distance];
                written++;
            }
        }

        throw new FormatException("Missing LZ4 final sequence.");
    }

    /// <summary>Validates the decoded block size.</summary>
    /// <param name="written">Decoded size.</param>
    /// <param name="expected">Expected size.</param>
    /// <param name="exact">Whether exact size is required.</param>
    /// <exception cref="FormatException">Size mismatch.</exception>
    private static void ValidateLength(int written, int expected, bool exact)
    {
        if (exact && written != expected)
        {
            throw new FormatException("LZ4 output length mismatch.");
        }
    }

    /// <summary>Writes optional length extension bytes.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="length">Sequence length.</param>
    private static void WriteLength(Stream output, int length)
    {
        if (length < LengthMask)
        {
            return;
        }

        var remaining = length - LengthMask;
        while (remaining >= ExtensionMaximum)
        {
            output.WriteByte(ExtensionMaximum);
            remaining -= ExtensionMaximum;
        }

        output.WriteByte((byte)remaining);
    }

    /// <summary>Reads an extended length without exceeding its bound.</summary>
    /// <param name="data">Block bytes.</param>
    /// <param name="position">Input cursor.</param>
    /// <param name="length">Token length.</param>
    /// <param name="bound">Maximum length.</param>
    /// <returns>Length.</returns>
    /// <exception cref="FormatException">Invalid length.</exception>
    private static int ReadLength(byte[] data, ref int position, int length, int bound)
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
