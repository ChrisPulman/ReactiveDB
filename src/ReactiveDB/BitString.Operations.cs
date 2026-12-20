// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Provides operations on immutable packed bit strings.</summary>
public sealed partial class BitString
{
    /// <summary>Counts the set bits.</summary>
    /// <returns>The number of one bits.</returns>
    public int CountOnes()
    {
        var count = 0;
        var words = MemoryMarshal.Cast<byte, ulong>(Bytes);
        foreach (var word in words)
        {
            count += BitOperations.PopCount(word);
        }

        foreach (var item in Bytes[(words.Length * sizeof(ulong))..])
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
        const int probeLength = 15;
        var limit = Length - value.Length;
        if (value.Length >= probeLength && limit >= 0)
        {
            return FindAligned(value, limit);
        }

        for (var start = 0; start <= limit; start++)
        {
            if (Matches(value, start))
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
        return new(bytes, Length);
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

        return new(bytes, length);
    }

    /// <summary>Searches for a full byte of the pattern at each possible alignment.</summary>
    /// <param name="value">Pattern of at least fifteen bits.</param>
    /// <param name="limit">Last possible start position.</param>
    /// <returns>First matching position or minus one.</returns>
    private int FindAligned(BitString value, int limit)
    {
        const int bitsPerByte = 8;
        var best = limit + 1;
        for (var offset = 0; offset < bitsPerByte && best > 0; offset++)
        {
            var probe = (byte)((value._bytes[0] << offset) | (value._bytes[1] >> (bitsPerByte - offset)));
            var first = offset == 0 ? 0 : 1;
            var end = ((best - 1 + offset) / bitsPerByte) + 1;
            while (first < end)
            {
                var found = Bytes[first..end].IndexOf(probe);
                if (found < 0)
                {
                    break;
                }

                first += found;
                var start = (first * bitsPerByte) - offset;
                if (Matches(value, start))
                {
                    best = start;
                    break;
                }

                first++;
            }
        }

        return best <= limit ? best : -1;
    }

    /// <summary>Checks a candidate position including any partial trailing byte.</summary>
    /// <param name="value">Pattern.</param>
    /// <param name="start">Candidate bit index.</param>
    /// <returns>Whether every bit matches.</returns>
    private bool Matches(BitString value, int start)
    {
        const int bitsPerByte = 8;
        const int byteMask = 255;
        for (var chunk = 0; chunk < value.ByteCount; chunk++)
        {
            var offset = chunk * bitsPerByte;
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
            if ((actual & mask) == value._bytes[chunk])
            {
                continue;
            }

            return false;
        }

        return true;
    }
}
