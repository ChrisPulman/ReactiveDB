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
        for (var destination = 0; destination < bytes.Length; destination++)
        {
            var source = left ? destination + offset : destination - offset;
            if ((uint)source < (uint)_bytes.Length)
            {
                bytes[destination] = (byte)(left ? _bytes[source] << shift : _bytes[source] >> shift);
            }

            if (shift != 0)
            {
                var adjacent = left ? source + 1 : source - 1;
                if ((uint)adjacent < (uint)_bytes.Length)
                {
                    bytes[destination] |= (byte)(left
                        ? _bytes[adjacent] >> (BitsPerByte - shift)
                        : _bytes[adjacent] << (BitsPerByte - shift));
                }
            }
        }

        var remainder = Length % BitsPerByte;
        if (remainder != 0)
        {
            bytes[^1] &= (byte)(byte.MaxValue << (BitsPerByte - remainder));
        }

        return new(bytes, Length);
    }
}
