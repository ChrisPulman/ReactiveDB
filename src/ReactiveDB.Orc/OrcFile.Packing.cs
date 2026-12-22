// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC files.</summary>
public static partial class OrcFile
{
    /// <summary>Number of bits in a packed byte.</summary>
    private const int PackingByteBits = 8;

    /// <summary>Decodes the ORC five-bit width code.</summary>
    /// <param name="encoded">The encoded width.</param>
    /// <returns>The bit width.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int BitWidth(int encoded)
    {
        ReadOnlySpan<byte> widths = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 26, 28, 30, 32, 40, 48, 56, 64];
        return widths[encoded];
    }

    /// <summary>Reads an unsigned, big-endian integer.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="offset">The current position, advanced by the read.</param>
    /// <param name="bytes">The integer length in bytes.</param>
    /// <returns>The unsigned integer.</returns>
    /// <exception cref="FormatException">Truncated packed stream.</exception>
    private static ulong ReadBigEndian(ReadOnlySpan<byte> input, ref int offset, int bytes)
    {
        if (bytes > input.Length - offset)
        {
            throw new FormatException("Truncated or invalid ORC big-endian integer.");
        }

        ulong value = 0;
        var end = offset + bytes;
        while (offset < end)
        {
            value = (value << PackingByteBits) | input[offset];
            offset++;
        }

        return value;
    }

    /// <summary>Unpacks MSB-first integers, consuming final byte padding.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="offset">The current position, advanced past the packed run.</param>
    /// <param name="width">The number of bits per integer.</param>
    /// <param name="output">The destination for raw integer bits.</param>
    /// <exception cref="FormatException">Truncated packed stream.</exception>
    private static void Unpack(ReadOnlySpan<byte> input, ref int offset, int width, Span<long> output)
    {
        var required = (((long)output.Length * width) + PackingByteBits - 1) / PackingByteBits;
        if (required > input.Length - offset)
        {
            throw new FormatException("Truncated ORC packed integers.");
        }

        var remaining = 0;
        var current = 0;
        for (var index = 0; index < output.Length; index++)
        {
            ulong value = 0;
            var needed = width;
            while (needed > 0)
            {
                if (remaining == 0)
                {
                    current = input[offset];
                    offset++;
                    remaining = PackingByteBits;
                }

                var take = Math.Min(remaining, needed);
                remaining -= take;
                value = (value << take) | (uint)((current >> remaining) & ((1 << take) - 1));
                needed -= take;
            }

            output[index] = unchecked((long)value);
        }
    }
}
