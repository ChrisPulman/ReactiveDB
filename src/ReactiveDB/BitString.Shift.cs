// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Provides fixed-width shifts of packed bit strings.</summary>
public sealed partial class BitString
{
    /// <summary>Shifts bits while preserving the logical width.</summary>
    /// <param name="count">The nonnegative shift distance.</param>
    /// <param name="left">Whether to shift toward the most significant bit.</param>
    /// <returns>The shifted immutable value.</returns>
    /// <exception cref="FormatException">The shift distance is negative.</exception>
    internal BitString Shift(Int128 count, bool left)
    {
        if (count < 0)
        {
            throw new FormatException("A bit shift count cannot be negative.");
        }

        if (count == 0)
        {
            return this;
        }

        var bytes = new byte[_bytes.Length];
        if (count >= Length)
        {
            return new(bytes, Length);
        }

        var distance = (int)count;
        var offset = distance / BitsPerByte;
        var shift = distance % BitsPerByte;
        var input = left ? Bytes[offset..] : Bytes[..(ByteCount - offset)];
        var output = left ? bytes.AsSpan(0, input.Length) : bytes.AsSpan(offset);
        if (shift == 0)
        {
            input.CopyTo(output);
        }
        else if (left)
        {
            for (var i = 0; i < input.Length - 1; i++)
            {
                output[i] = (byte)((input[i] << shift) | (input[i + 1] >> (BitsPerByte - shift)));
            }

            output[^1] = (byte)(input[^1] << shift);
        }
        else
        {
            output[0] = (byte)(input[0] >> shift);
            for (var i = 1; i < input.Length; i++)
            {
                output[i] = (byte)((input[i] >> shift) | (input[i - 1] << (BitsPerByte - shift)));
            }
        }

        return WithClearedPadding(bytes);
    }
}
