// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC streams.</summary>
public static partial class OrcFile
{
    /// <summary>Decodes bounded RLE version two integer runs.</summary>
    /// <param name="input">Encoded runs.</param>
    /// <param name="count">Expected value count.</param>
    /// <param name="signed">Whether literals use zigzag encoding.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The decoded values.</returns>
    /// <exception cref="FormatException">The stream is malformed.</exception>
    private static long[] IntegersV2(ReadOnlySpan<byte> input, int count, bool signed, CancellationToken token)
    {
        const int modeShift = 6;
        const int patchedMode = 2;
        var output = new long[count];
        var offset = 0;
        var written = 0;
        while (written < count)
        {
            token.ThrowIfCancellationRequested();
            var first = V2HeaderByte(input, ref offset);
            if ((first >> modeShift) == patchedMode)
            {
                PatchedBase(input, ref offset, first, output, ref written);
                continue;
            }

            var length = V2RunLength(input, ref offset, first);
            if (length > count - written)
            {
                throw new FormatException("Integer run exceeds expected count.");
            }

            V2Run(input, ref offset, first, output.AsSpan(written, length), signed);
            written += length;
        }

        if (offset != input.Length)
        {
            throw new FormatException("Trailing integer stream bytes.");
        }

        return output;
    }

    /// <summary>Reads a required header byte.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="offset">Current position.</param>
    /// <returns>The header byte.</returns>
    /// <exception cref="FormatException">The header is truncated.</exception>
    private static byte V2HeaderByte(ReadOnlySpan<byte> input, ref int offset)
    {
        if (offset >= input.Length)
        {
            throw new FormatException("Truncated integer header.");
        }

        var value = input[offset];
        offset++;
        return value;
    }

    /// <summary>Reads the run length.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="offset">Current position.</param>
    /// <param name="first">First header byte.</param>
    /// <returns>The run length.</returns>
    private static int V2RunLength(ReadOnlySpan<byte> input, ref int offset, byte first)
    {
        const int modeShift = 6;
        const int repeatMask = 7;
        const int minimumRepeat = 3;
        const int byteShift = 8;
        return (first >> modeShift) == 0
            ? (first & repeatMask) + minimumRepeat
            : ((first & 1) << byteShift) + V2HeaderByte(input, ref offset) + 1;
    }

    /// <summary>Decodes a nonpatched run.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="offset">Current position.</param>
    /// <param name="first">First header byte.</param>
    /// <param name="run">Destination values.</param>
    /// <param name="signed">Whether literals are signed.</param>
    private static void V2Run(ReadOnlySpan<byte> input, ref int offset, byte first, Span<long> run, bool signed)
    {
        const int modeShift = 6;
        const int repeatWidthShift = 3;
        const int repeatWidthMask = 7;
        const int widthMask = 31;
        var mode = first >> modeShift;
        if (mode == 0)
        {
            var literal = ReadBigEndian(input, ref offset, ((first >> repeatWidthShift) & repeatWidthMask) + 1);
            run.Fill(signed ? Zigzag(literal) : unchecked((long)literal));
            return;
        }

        var width = (first >> 1) & widthMask;
        if (mode == 1)
        {
            Unpack(input, ref offset, BitWidth(width), run);
            V2SignedLiterals(run, signed);
            return;
        }

        V2Delta(input, ref offset, width, run, signed);
    }

    /// <summary>Converts signed literals.</summary>
    /// <param name="run">Literal values.</param>
    /// <param name="signed">Whether conversion is needed.</param>
    private static void V2SignedLiterals(Span<long> run, bool signed)
    {
        if (!signed)
        {
            return;
        }

        for (var i = 0; i < run.Length; i++)
        {
            run[i] = Zigzag(unchecked((ulong)run[i]));
        }
    }

    /// <summary>Decodes fixed or variable delta values.</summary>
    /// <param name="input">Encoded bytes.</param>
    /// <param name="offset">Current position.</param>
    /// <param name="width">Encoded delta width.</param>
    /// <param name="run">Destination values.</param>
    /// <param name="signed">Whether the initial literal is signed.</param>
    /// <exception cref="FormatException">The run has too few values.</exception>
    private static void V2Delta(ReadOnlySpan<byte> input, ref int offset, int width, Span<long> run, bool signed)
    {
        const int initialValues = 2;
        var literal = Varint(input, ref offset);
        run[0] = signed ? Zigzag(literal) : unchecked((long)literal);
        if (run.Length < initialValues)
        {
            throw new FormatException("Delta run needs at least two values.");
        }

        var delta = Zigzag(Varint(input, ref offset));
        run[1] = unchecked(run[0] + delta);
        if (width != 0)
        {
            Unpack(input, ref offset, BitWidth(width), run[initialValues..]);
        }

        for (var i = initialValues; i < run.Length; i++)
        {
            var magnitude = delta < 0 ? unchecked(-run[i]) : run[i];
            run[i] = unchecked(run[i - 1] + (width == 0 ? delta : magnitude));
        }
    }
}
