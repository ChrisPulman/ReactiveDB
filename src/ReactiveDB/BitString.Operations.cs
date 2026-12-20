// Copyright (c) Chris Pulman. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Provides operations on immutable packed bit strings.</summary>
public sealed partial class BitString
{
    /// <summary>Counts the set bits.</summary>
    /// <returns>The number of one bits.</returns>
    public int CountOnes()
    {
        var count = 0;
        foreach (var item in _bytes)
        {
            count += BitOperations.PopCount((uint)item);
        }

        return count;
    }

    /// <summary>Finds the first ordinal occurrence of a bit string.</summary>
    /// <param name="value">The bit string to find.</param>
    /// <returns>The zero-based position, or minus one if absent.</returns>
    public int IndexOf(BitString value)
    {
        ArgumentNullException.ThrowIfNull(value);
        const int bitsPerByte = 8;
        const int byteMask = 255;
        for (var start = 0; start <= Length - value.Length; start++)
        {
            var matched = true;
            for (var offset = 0; offset < value.Length; offset += bitsPerByte)
            {
                var source = start + offset;
                var shift = source % bitsPerByte;
                var index = source / bitsPerByte;
                var actual = (_bytes[index] << shift) & byteMask;
                if (shift != 0 && index + 1 < _bytes.Length)
                {
                    actual |= _bytes[index + 1] >> (bitsPerByte - shift);
                }

                var remaining = Math.Min(bitsPerByte, value.Length - offset);
                var mask = (byteMask << (bitsPerByte - remaining)) & byteMask;
                if ((actual & mask) != value._bytes[offset / bitsPerByte])
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                return start;
            }
        }

        return -1;
    }

    /// <summary>Returns a bit string with the selected bit set.</summary>
    /// <param name="index">The zero-based bit position.</param>
    /// <param name="value">The new bit value.</param>
    /// <returns>The resulting immutable bit string.</returns>
    public BitString SetBit(int index, bool value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
        const int bitsPerByte = 8;
        const int highBit = 128;
        var bytes = (byte[])_bytes.Clone();
        var mask = highBit >> (index % bitsPerByte);
        var byteIndex = index / bitsPerByte;
        bytes[byteIndex] = (byte)(value ? bytes[byteIndex] | mask : bytes[byteIndex] & ~mask);
        return new BitString(bytes, Length);
    }

    /// <summary>Pads the left side with zero bits to the requested length.</summary>
    /// <param name="length">The target length, at least the current length.</param>
    /// <returns>The padded immutable bit string.</returns>
    public BitString PadLeft(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, Length);
        if (length == Length)
        {
            return this;
        }

        const int bitsPerByte = 8;
        var bytes = new byte[(length / bitsPerByte) + (length % bitsPerByte == 0 ? 0 : 1)];
        var padding = length - Length;
        var byteOffset = padding / bitsPerByte;
        var shift = padding % bitsPerByte;
        for (var index = 0; index < _bytes.Length; index++)
        {
            bytes[byteOffset + index] |= (byte)(_bytes[index] >> shift);
            if (shift != 0 && byteOffset + index + 1 < bytes.Length)
            {
                bytes[byteOffset + index + 1] |= (byte)(_bytes[index] << (bitsPerByte - shift));
            }
        }

        return new BitString(bytes, length);
    }
}
