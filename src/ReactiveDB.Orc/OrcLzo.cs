// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Expands one raw LZO1X block with no history across ORC chunk boundaries.</summary>
internal static class OrcLzo
{
    /// <summary>First long-distance instruction.</summary>
    private const int LongStart = 16;

    /// <summary>First medium-distance instruction.</summary>
    private const int MediumStart = 32;

    /// <summary>First compact instruction.</summary>
    private const int CompactStart = 64;

    /// <summary>Number of bits carrying a trailing literal count.</summary>
    private const int TailBits = 2;

    /// <summary>Mask for trailing literals.</summary>
    private const int TailMask = 3;

    /// <summary>Initial literal bias and end marker opcode.</summary>
    private const int Marker = 17;

    /// <summary>Decodes a raw instruction sequence into a caller-bounded buffer.</summary>
    /// <param name="input">One nonempty ORC chunk.</param>
    /// <param name="output">Maximum permitted output for this chunk.</param>
    /// <returns>Decoded byte count.</returns>
    /// <exception cref="FormatException">The block has an invalid end marker or match.</exception>
    internal static int Decode(ReadOnlySpan<byte> input, Span<byte> output)
    {
        const int literalMask = 15;
        const int literalBias = 3;
        var written = 0;
        var state = 0;
        var code = Take(ref input);
        if (code > Marker)
        {
            state = code - Marker;
            CopyLiterals(ref input, output, ref written, state);
            code = Take(ref input);
        }

        while (true)
        {
            if (code < LongStart && state == 0)
            {
                state = literalBias + Length(ref input, code, literalMask);
            }
            else
            {
                var (distance, length, tail) = Match(ref input, code, state);
                if (distance == 0)
                {
                    VerifyEnd(code, tail, input);
                    return written;
                }

                if (distance > written || length > output.Length - written)
                {
                    throw new FormatException("LZO match exceeds block bounds.");
                }

                RawMatch.Copy(output, written, distance, length);
                written += length;
                state = tail;
            }

            CopyLiterals(ref input, output, ref written, state);
            code = Take(ref input);
        }
    }

    /// <summary>Requires a canonical marker at the exact chunk boundary.</summary>
    /// <param name="code">Final opcode.</param>
    /// <param name="tail">Trailing literal count.</param>
    /// <param name="input">Bytes following the marker.</param>
    /// <exception cref="FormatException">The block terminator is invalid.</exception>
    private static void VerifyEnd(int code, int tail, ReadOnlySpan<byte> input)
    {
        if (code != Marker || tail != 0 || !input.IsEmpty)
        {
            throw new FormatException("Invalid LZO end marker.");
        }
    }

    /// <summary>Unpacks a match instruction. Distance zero denotes the end marker.</summary>
    /// <param name="input">Remaining operands.</param>
    /// <param name="code">Instruction byte.</param>
    /// <param name="state">Number of literals immediately preceding this instruction.</param>
    /// <returns>Distance, length and following literal count.</returns>
    private static (int Distance, int Length, int Tail) Match(ref ReadOnlySpan<byte> input, int code, int state)
    {
        const int shortBias = 2049;
        const int shortLength = 2;
        const int distantLength = 3;
        const int compactShift = 3;
        const int compactMask = 7;
        const int lengthShift = 5;
        if (code >= CompactStart)
        {
            var distance = 1 + ((code >> TailBits) & compactMask) + (Take(ref input) << compactShift);
            return (distance, 1 + (code >> lengthShift), code & TailMask);
        }

        if (code < LongStart)
        {
            var bits = (code >> TailBits) + (Take(ref input) << TailBits);
            return state > TailMask
                ? (bits + shortBias, distantLength, code & TailMask)
                : (bits + 1, shortLength, code & TailMask);
        }

        return WideMatch(ref input, code);
    }

    /// <summary>Reads the two-byte little-endian backreference after its optional length.</summary>
    /// <param name="input">Remaining operands.</param>
    /// <param name="code">Instruction byte.</param>
    /// <returns>Decoded match parameters or a zero distance for termination.</returns>
    private static (int Distance, int Length, int Tail) WideMatch(ref ReadOnlySpan<byte> input, int code)
    {
        const int highBit = 8;
        const int highShift = 11;
        const int baseDistance = 16_384;
        const int mediumMask = 31;
        const int longMask = 7;
        const int lengthBias = 2;
        const int byteBits = 8;
        var medium = code >= MediumStart;
        var length = lengthBias + Length(ref input, code, medium ? mediumMask : longMask);
        var low = Take(ref input);
        var word = low | (Take(ref input) << byteBits);
        var offset = word >> TailBits;
        if (medium)
        {
            return (offset + 1, length, word & TailMask);
        }

        offset += (code & highBit) << highShift;
        return (offset == 0 ? 0 : baseDistance + offset, length, word & TailMask);
    }

    /// <summary>Reads an extended length. A 23-bit ORC chunk cannot supply enough 255-byte increments to overflow an Int32.</summary>
    /// <param name="input">Remaining operands.</param>
    /// <param name="code">Instruction byte.</param>
    /// <param name="mask">Length field mask.</param>
    /// <returns>Length before opcode-specific bias.</returns>
    private static int Length(ref ReadOnlySpan<byte> input, int code, int mask)
    {
        var length = code & mask;
        if (length != 0)
        {
            return length;
        }

        length = mask;
        var extension = Take(ref input);
        while (extension == 0)
        {
            length += byte.MaxValue;
            extension = Take(ref input);
        }

        return length + extension;
    }

    /// <summary>Copies a validated literal span and advances both cursors.</summary>
    /// <param name="input">Remaining bytes.</param>
    /// <param name="output">Chunk destination.</param>
    /// <param name="written">Decoded length.</param>
    /// <param name="length">Literal count.</param>
    /// <exception cref="FormatException">A literal span exceeds either buffer.</exception>
    private static void CopyLiterals(ref ReadOnlySpan<byte> input, Span<byte> output, ref int written, int length)
    {
        if (length > input.Length || length > output.Length - written)
        {
            throw new FormatException("LZO literals exceed block bounds.");
        }

        input[..length].CopyTo(output[written..]);
        input = input[length..];
        written += length;
    }

    /// <summary>Consumes one required byte from the chunk.</summary>
    /// <param name="input">Remaining bytes.</param>
    /// <returns>Next operand.</returns>
    /// <exception cref="FormatException">The instruction is truncated.</exception>
    private static int Take(ref ReadOnlySpan<byte> input)
    {
        if (input.IsEmpty)
        {
            throw new FormatException("Truncated LZO instruction.");
        }

        var value = input[0];
        input = input[1..];
        return value;
    }
}
