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
        var output = new byte[expectedLength];
        _ = DecompressBounded(compressed, output, true);
        return output;
    }

    /// <summary>Decodes one raw block within a bounded destination.</summary>
    /// <param name="compressed">Raw bytes.</param>
    /// <param name="output">Output destination.</param>
    /// <param name="exact">Whether the bound must be filled.</param>
    /// <returns>Decoded byte count.</returns>
    /// <exception cref="FormatException">Invalid compressed block.</exception>
    internal static int DecompressBounded(ReadOnlySpan<byte> compressed, Span<byte> output, bool exact)
    {
        var written = RawLz4.Decode(compressed, output);
        ValidateLength(written, output.Length, exact);
        return written;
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
}
