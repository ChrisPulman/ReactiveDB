// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Encodes portable raw LZ4 blocks.</summary>
internal static class RawLz4Encoder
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

    /// <summary>Writes one raw LZ4 block to a caller-owned stream.</summary>
    /// <param name="data">Source bytes.</param>
    /// <param name="output">Writable destination, left open.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    internal static void Compress(ReadOnlySpan<byte> data, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var anchor = 0;
        var position = 1;
        while (position <= data.Length - MatchStartMargin)
        {
            if (!data.Slice(position, MinimumMatch).SequenceEqual(data.Slice(position - 1, MinimumMatch)))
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
            output.Write(data.Slice(anchor, literals));
            output.WriteByte(1);
            output.WriteByte(0);
            WriteLength(output, match);
            position = end;
            anchor = end;
        }

        var tail = data.Length - anchor;
        output.WriteByte((byte)(Math.Min(tail, LengthMask) << MinimumMatch));
        WriteLength(output, tail);
        output.Write(data[anchor..]);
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
