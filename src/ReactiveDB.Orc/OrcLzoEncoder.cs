// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Writes raw LZO1X blocks with distance-one run compression.</summary>
internal static class OrcLzoEncoder
{
    /// <summary>Minimum repeated run worth replacing with a match.</summary>
    private const int MinimumRun = 5;

    /// <summary>Largest literal tail carried by a match.</summary>
    private const int MaximumTail = 3;

    /// <summary>Initial literal count bias and stream terminator.</summary>
    private const int Marker = 17;

    /// <summary>Medium-distance match opcode.</summary>
    private const int MatchCode = 32;

    /// <summary>Largest inline medium-match length field.</summary>
    private const int MatchMask = 31;

    /// <summary>Bias applied to medium-match lengths.</summary>
    private const int MatchBias = 2;

    /// <summary>Largest inline ordinary literal length field.</summary>
    private const int LiteralMask = 15;

    /// <summary>Writes one complete raw block without closing the destination.</summary>
    /// <param name="data">Uncompressed block.</param>
    /// <param name="output">Destination for the raw instruction stream.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    internal static void Compress(ReadOnlySpan<byte> data, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var start = FindRun(data, 0, out var end);
        WriteLiterals(data[..(start == data.Length ? start : start + 1)], output, true);
        while (start < data.Length)
        {
            var next = FindRun(data, end, out var nextEnd);
            var literals = data[end..(next == data.Length ? next : next + 1)];
            var tail = literals.Length <= MaximumTail ? literals.Length : 0;
            WriteMatch(end - start - 1, tail, output);
            if (tail != 0)
            {
                output.Write(literals);
            }
            else
            {
                WriteLiterals(literals, output, false);
            }

            start = next;
            end = nextEnd;
        }

        output.WriteByte(Marker);
        output.WriteByte(0);
        output.WriteByte(0);
    }

    /// <summary>Finds the next profitable repeated-byte run in one forward pass.</summary>
    /// <param name="data">Source bytes.</param>
    /// <param name="position">First byte to inspect.</param>
    /// <param name="end">Exclusive run end, or source length when absent.</param>
    /// <returns>Run start, or source length when absent.</returns>
    private static int FindRun(ReadOnlySpan<byte> data, int position, out int end)
    {
        while (position < data.Length)
        {
            end = position + 1;
            while (end < data.Length && data[end] == data[position])
            {
                end++;
            }

            if (end - position >= MinimumRun)
            {
                return position;
            }

            position = end;
        }

        end = data.Length;
        return data.Length;
    }

    /// <summary>Writes a literal span using initial or ordinary length coding.</summary>
    /// <param name="data">Literal bytes.</param>
    /// <param name="output">Instruction destination.</param>
    /// <param name="initial">Whether this is the first instruction.</param>
    private static void WriteLiterals(ReadOnlySpan<byte> data, Stream output, bool initial)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (initial && data.Length <= byte.MaxValue - Marker)
        {
            output.WriteByte((byte)(data.Length + Marker));
        }
        else
        {
            var length = data.Length - MaximumTail;
            output.WriteByte((byte)(length <= LiteralMask ? length : 0));
            if (length > LiteralMask)
            {
                WriteExtension(length - LiteralMask, output);
            }
        }

        output.Write(data);
    }

    /// <summary>Writes a distance-one match and its following literal count.</summary>
    /// <param name="length">Repeated bytes after the seed literal.</param>
    /// <param name="tail">Literal count immediately following this match.</param>
    /// <param name="output">Instruction destination.</param>
    private static void WriteMatch(int length, int tail, Stream output)
    {
        var field = length - MatchBias;
        output.WriteByte((byte)(MatchCode | (field <= MatchMask ? field : 0)));
        if (field > MatchMask)
        {
            WriteExtension(field - MatchMask, output);
        }

        output.WriteByte((byte)tail);
        output.WriteByte(0);
    }

    /// <summary>Writes a positive LZO length extension.</summary>
    /// <param name="length">Length beyond the opcode mask.</param>
    /// <param name="output">Instruction destination.</param>
    private static void WriteExtension(int length, Stream output)
    {
        while (length > byte.MaxValue)
        {
            output.WriteByte(0);
            length -= byte.MaxValue;
        }

        output.WriteByte((byte)length);
    }
}
