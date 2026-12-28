// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC files.</summary>
public static partial class OrcFile
{
    /// <summary>Minimum length of a repeated byte run.</summary>
    private const int ByteRepeatMinimum = 3;

    /// <summary>Number of bits in an ORC byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Checks the maximum expansion of complete two-byte repeat runs.</summary>
    /// <param name="length">Encoded stream length.</param>
    /// <param name="count">Expected output length.</param>
    /// <exception cref="FormatException">The stream cannot encode the declared count.</exception>
    private static void CheckByteCapacity(int length, int count)
    {
        const int maximumExpansion = (sbyte.MaxValue + ByteRepeatMinimum) / 2;
        if (count > (long)length * maximumExpansion)
        {
            throw new FormatException("ORC byte count exceeds encoded stream capacity.");
        }
    }

    /// <summary>Decodes an ORC byte run-length encoded stream.</summary>
    /// <param name="input">Complete encoded stream.</param>
    /// <param name="count">Expected number of bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Decoded bytes.</returns>
    /// <exception cref="FormatException">The stream or expected count is invalid.</exception>
    private static byte[] DecodeBytes(ReadOnlySpan<byte> input, int count, CancellationToken token)
    {
        CheckByteCapacity(input.Length, count);
        var output = new byte[count];
        var offset = 0;
        var written = 0;
        while (written < count)
        {
            token.ThrowIfCancellationRequested();
            if (offset >= input.Length)
            {
                throw new FormatException("Truncated ORC byte stream.");
            }

            var header = unchecked((sbyte)input[offset]);
            offset++;
            var length = header >= 0 ? header + ByteRepeatMinimum : -header;
            if (length > count - written)
            {
                throw new FormatException("ORC byte run exceeds the expected count.");
            }

            var consumed = header >= 0 ? 1 : length;
            if (consumed > input.Length - offset)
            {
                throw new FormatException("Truncated ORC byte run.");
            }

            if (header >= 0)
            {
                output.AsSpan(written, length).Fill(input[offset]);
            }
            else
            {
                input.Slice(offset, length).CopyTo(output.AsSpan(written));
            }

            offset += consumed;
            written += length;
        }

        if (offset != input.Length)
        {
            throw new FormatException("Trailing bytes in ORC byte stream.");
        }

        return output;
    }

    /// <summary>Decodes an ORC bit stream in most-significant-bit-first order.</summary>
    /// <param name="input">Complete encoded stream.</param>
    /// <param name="count">Expected number of bits.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Decoded bits.</returns>
    /// <exception cref="FormatException">The stream or expected count is invalid.</exception>
    private static bool[] DecodeBits(ReadOnlySpan<byte> input, int count, CancellationToken token)
    {
        var bytes = DecodeBytes(input, (count + BitsPerByte - 1) / BitsPerByte, token);
        var output = new bool[count];
        for (var index = 0; index < count; index++)
        {
            if (index % BitsPerByte == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            output[index] = (bytes[index / BitsPerByte] & (1 << (BitsPerByte - 1 - (index % BitsPerByte)))) != 0;
        }

        return output;
    }
}
