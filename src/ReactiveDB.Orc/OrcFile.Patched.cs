// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC files.</summary>
public static partial class OrcFile
{
    /// <summary>Decodes one patched base integer run.</summary>
    /// <param name="input">Encoded stream.</param>
    /// <param name="offset">Current stream position.</param>
    /// <param name="first">Already consumed run header.</param>
    /// <param name="output">Destination values.</param>
    /// <param name="written">Destination position.</param>
    /// <exception cref="FormatException">The run is malformed.</exception>
    private static void PatchedBase(ReadOnlySpan<byte> input, ref int offset, byte first, Span<long> output, ref int written)
    {
        const int headerBytes = 3;
        const int byteBits = 8;
        const int widthMask = 31;
        const int widthShift = 1;
        const int sizeShift = 5;
        const int runHighMask = 1;
        if (input.Length - offset < headerBytes)
        {
            throw new FormatException("Truncated patched base header.");
        }

        var width = BitWidth((first >> widthShift) & widthMask);
        var count = (((first & runHighMask) << byteBits) | input[offset]) + 1;
        offset++;
        var third = input[offset];
        offset++;
        var fourth = input[offset];
        offset++;
        var baseBytes = (third >> sizeShift) + 1;
        var patchWidth = BitWidth(third & widthMask);
        var gapWidth = (fourth >> sizeShift) + 1;
        var patchCount = fourth & widthMask;
        if (count > output.Length - written || patchCount == 0 || patchWidth + gapWidth > sizeof(ulong) * byteBits || width >= sizeof(ulong) * byteBits)
        {
            throw new FormatException("Invalid patched base widths or run length.");
        }

        var rawBase = ReadBigEndian(input, ref offset, baseBytes);
        var sign = 1UL << ((baseBytes * byteBits) - 1);
        var magnitude = rawBase & ~sign;
        var baseValue = (rawBase & sign) != 0 ? -(long)magnitude : (long)magnitude;
        var values = output.Slice(written, count);
        Unpack(input, ref offset, width, values);
        ApplyBasePatches(input, ref offset, values, width, patchWidth, gapWidth, patchCount);

        for (var index = 0; index < count; index++)
        {
            try
            {
                values[index] = checked((long)((Int128)baseValue + unchecked((ulong)values[index])));
            }
            catch (OverflowException exception)
            {
                throw new FormatException("Patched base value overflow.", exception);
            }
        }

        written += count;
    }

    /// <summary>Applies packed patches to low bits.</summary>
    /// <param name="input">Encoded stream.</param>
    /// <param name="offset">Stream position.</param>
    /// <param name="values">Low bits.</param>
    /// <param name="width">Low bit width.</param>
    /// <param name="patchWidth">Patch width.</param>
    /// <param name="gapWidth">Gap width.</param>
    /// <param name="patchCount">Patch count.</param>
    /// <exception cref="FormatException">The patches are malformed.</exception>
    private static void ApplyBasePatches(ReadOnlySpan<byte> input, ref int offset, Span<long> values, int width, int patchWidth, int gapWidth, int patchCount)
    {
        const int maximumGap = 255;
        const int maximumPatches = 31;
        Span<long> scratch = stackalloc long[maximumPatches];
        var patches = scratch[..patchCount];
        var packedWidth = patchWidth + gapWidth;

        // Patch entries use the next representable ORC fixed bit width.
        var encodedWidth = 0;
        while (BitWidth(encodedWidth) < packedWidth)
        {
            encodedWidth++;
        }

        Unpack(input, ref offset, BitWidth(encodedWidth), patches);
        var patchMask = (1UL << patchWidth) - 1;
        var position = 0;
        var pendingGap = 0;
        for (var index = 0; index < patches.Length; index++)
        {
            var entry = unchecked((ulong)patches[index]);
            var gap = entry >> patchWidth;
            var patch = entry & patchMask;
            if (gap > ((1UL << gapWidth) - 1))
            {
                throw new FormatException("Invalid patch gap.");
            }

            pendingGap += (int)gap;
            if (gap == maximumGap && patch == 0)
            {
                if (index == patches.Length - 1)
                {
                    throw new FormatException("Unterminated extended patch gap.");
                }

                continue;
            }

            var fullGap = pendingGap;
            position += pendingGap;
            pendingGap = 0;
            ValidateBasePatch(position, values.Length, index, fullGap, patch, width);

            values[position] = unchecked((long)(unchecked((ulong)values[position]) | (patch << width)));
        }
    }

    /// <summary>Checks one patch position and value.</summary>
    /// <param name="position">Patch position.</param>
    /// <param name="count">Run length.</param>
    /// <param name="index">Patch index.</param>
    /// <param name="gap">Accumulated gap.</param>
    /// <param name="patch">Patch value.</param>
    /// <param name="width">Low bit width.</param>
    /// <exception cref="FormatException">The patch is invalid.</exception>
    private static void ValidateBasePatch(int position, int count, int index, int gap, ulong patch, int width)
    {
        if (position >= count || (index > 0 && gap == 0) || patch > (ulong.MaxValue >> width))
        {
            throw new FormatException("Invalid patch position or value.");
        }
    }
}
