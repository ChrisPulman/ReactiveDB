// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC files.</summary>
public static partial class OrcFile
{
    /// <summary>The minimum length of a repeated integer run.</summary>
    private const int IntegerRepeatMinimum = 3;

    /// <summary>Decodes an ORC integer stream.</summary>
    /// <param name="input">The encoded stream.</param>
    /// <param name="count">The required number of integers.</param>
    /// <param name="signed">Whether values use signed encoding.</param>
    /// <param name="v2">Whether the stream uses RLE version two.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The decoded integers.</returns>
    /// <exception cref="FormatException">The stream is malformed.</exception>
    private static long[] Integers(ReadOnlySpan<byte> input, int count, bool signed, bool v2, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        const int maximumRunValues = 512;
        if (count > (long)input.Length * maximumRunValues)
        {
            throw new FormatException("ORC integer count exceeds encoded stream capacity.");
        }

        if (v2)
        {
            return IntegersV2(input, count, signed, token);
        }

        var output = new long[count];
        var offset = 0;
        var written = 0;
        while (written < count)
        {
            token.ThrowIfCancellationRequested();
            var control = ReadIntegerControl(input, ref offset);
            var length = control < 0 ? -control : control + IntegerRepeatMinimum;
            if (length > count - written)
            {
                throw new FormatException("ORC integer run exceeds the value count.");
            }

            var destination = output.AsSpan(written, length);
            DecodeIntegerRun(input, ref offset, control, signed, destination, token);
            written += length;
        }

        if (offset != input.Length)
        {
            throw new FormatException("Trailing ORC integer stream data.");
        }

        return output;
    }

    /// <summary>Reads a signed run control or delta byte.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="offset">The current stream offset.</param>
    /// <returns>The signed byte.</returns>
    /// <exception cref="FormatException">The stream is truncated.</exception>
    private static sbyte ReadIntegerControl(ReadOnlySpan<byte> input, ref int offset)
    {
        if (offset >= input.Length)
        {
            throw new FormatException("Truncated ORC integer run.");
        }

        var value = unchecked((sbyte)input[offset]);
        offset++;
        return value;
    }

    /// <summary>Decodes one integer run.</summary>
    /// <param name="input">The stream.</param>
    /// <param name="offset">The current stream offset.</param>
    /// <param name="control">The run control.</param>
    /// <param name="signed">Whether integers are signed.</param>
    /// <param name="output">The destination run.</param>
    /// <param name="token">The cancellation token.</param>
    private static void DecodeIntegerRun(ReadOnlySpan<byte> input, ref int offset, sbyte control, bool signed, Span<long> output, CancellationToken token)
    {
        if (control < 0)
        {
            for (var index = 0; index < output.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var raw = Varint(input, ref offset);
                output[index] = signed ? Zigzag(raw) : unchecked((long)raw);
            }

            return;
        }

        var delta = ReadIntegerControl(input, ref offset);
        var initial = Varint(input, ref offset);
        var value = signed ? Zigzag(initial) : unchecked((long)initial);
        for (var index = 0; index < output.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            output[index] = value;
            value = unchecked(value + delta);
        }
    }

    /// <summary>Decodes a signed zigzag integer.</summary>
    /// <param name="value">The unsigned encoded value.</param>
    /// <returns>The signed integer.</returns>
    private static long Zigzag(ulong value) => unchecked((long)(value >> 1) ^ -((long)value & 1));
}
