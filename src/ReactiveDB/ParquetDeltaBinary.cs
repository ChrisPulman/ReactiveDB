// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounded signed delta binary packed physical codec.</summary>
internal static class ParquetDeltaBinary
{
    /// <summary>Format bound.</summary>
    private const int MaxBlock = 1_048_576;

    /// <summary>Format bound.</summary>
    private const int MiniSize = 32;

    /// <summary>Format bound.</summary>
    private const int WideBits = 64;

    /// <summary>Format bound.</summary>
    private const int SignShift = 63;

    /// <summary>Format bound.</summary>
    private const int DefaultLimit = 1_000_000;

    /// <summary>Format bound.</summary>
    private const int BlockSize = 128;

    /// <summary>Format bound.</summary>
    private const int ByteBits = 8;

    /// <summary>Format bound.</summary>
    private const int VarBits = 7;

    /// <summary>Format bound.</summary>
    private const int MiniCount = 4;

    /// <summary>Format bound.</summary>
    private const int VarMask = 127;

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="values">The values encoding parameter.</param>
    /// <param name="int32">The int32 encoding parameter.</param>
    /// <returns>Codec result.</returns>
    /// <exception cref="ArgumentNullException">Null input.</exception>
    internal static byte[] Encode(long[] values, bool int32 = false)
    {
        ArgumentNullException.ThrowIfNull(values);
        var output = new List<byte>();
        Write(output, BlockSize);
        Write(output, MiniCount);
        Write(output, (ulong)values.Length);
        Write(output, Zig(values.Length == 0 ? 0 : Normalize(values[0], int32)));
        for (var start = 1; start < values.Length; start += BlockSize)
        {
            EncodeBlock(values, int32, output, start);
        }

        return output.ToArray();
    }

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="data">The data encoding parameter.</param>
    /// <param name="consumed">The consumed encoding parameter.</param>
    /// <param name="int32">The int32 encoding parameter.</param>
    /// <param name="maximumCount">The maximumCount encoding parameter.</param>
    /// <returns>Codec result.</returns>
    /// <exception cref="ArgumentNullException">Null input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Negative limit.</exception>
    internal static long[] Decode(byte[] data, out int consumed, bool int32 = false, int maximumCount = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(data);
        return DecodeSpan(data, out consumed, int32, maximumCount);
    }

    /// <summary>Reads a delta stream without copying the bytes that follow it.</summary>
    /// <param name="data">Remaining page payload.</param>
    /// <param name="consumed">Encoded stream length.</param>
    /// <param name="int32">Whether values use signed 32-bit arithmetic.</param>
    /// <param name="maximumCount">Largest permitted value count.</param>
    /// <returns>The decoded integers.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Negative count limit.</exception>
    /// <exception cref="InvalidDataException">The required block headers cannot fit.</exception>
    internal static long[] DecodeSpan(ReadOnlySpan<byte> data, out int consumed, bool int32, int maximumCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumCount);
        consumed = 0;
        var block = Read(data, ref consumed);
        var minis = Read(data, ref consumed);
        var count = Read(data, ref consumed);
        ValidateHeader(block, minis, count, maximumCount);

        var first = Unzig(Read(data, ref consumed));

        // The first value has no delta. Each remaining block needs a minimum and every width.
        const ulong firstValue = 1;
        if (((count + block - firstValue - 1) / block) * (minis + 1) > (ulong)(data.Length - consumed))
        {
            throw new InvalidDataException("Delta count exceeds encoded block capacity.");
        }

        var result = new long[(int)count];
        if (count != 0)
        {
            result[0] = Normalize(first, int32);
        }

        var position = 1;
        while (position < result.Length)
        {
            DecodeBlock(data, ref consumed, int32, block, minis, result, ref position);
        }

        return result;
    }

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="value">The value encoding parameter.</param>
    /// <param name="int32)">The int32) encoding parameter.</param>
    /// <returns>Codec result.</returns>
    private static long Normalize(long value, bool int32) => int32 ? unchecked((int)value) : value;

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="value)">The value) encoding parameter.</param>
    /// <returns>Codec result.</returns>
    private static ulong Zig(long value) => unchecked((ulong)((value << 1) ^ (value >> SignShift)));

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="value)">The value) encoding parameter.</param>
    /// <returns>Codec result.</returns>
    private static long Unzig(ulong value) => unchecked((long)(value >> 1) ^ -((long)value & 1));

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="data">The data encoding parameter.</param>
    /// <param name="offset">The offset encoding parameter.</param>
    /// <returns>Codec result.</returns>
    /// <exception cref="InvalidDataException">Malformed stream.</exception>
    private static byte Next(ReadOnlySpan<byte> data, ref int offset)
    {
        if (offset >= data.Length)
        {
            throw new InvalidDataException("Truncated delta stream.");
        }

        var value = data[offset];
        offset++;
        return value;
    }

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="data">The data encoding parameter.</param>
    /// <param name="offset">The offset encoding parameter.</param>
    /// <returns>Codec result.</returns>
    /// <exception cref="InvalidDataException">Malformed stream.</exception>
    private static ulong Read(ReadOnlySpan<byte> data, ref int offset)
    {
        ulong result = 0;
        var shift = 0;
        while (true)
        {
            var value = Next(data, ref offset);
            if (shift == SignShift && value > 1)
            {
                throw new InvalidDataException("Invalid variable integer.");
            }

            result |= (ulong)(value & VarMask) << shift;
            shift += VarBits;
            if (value < BlockSize)
            {
                return result;
            }
        }
    }

    /// <summary>Processes delta encoding values.</summary>
    /// <param name="output">The output encoding parameter.</param>
    /// <param name="value">The value encoding parameter.</param>
    private static void Write(List<byte> output, ulong value)
    {
        while (value >= BlockSize)
        {
            output.Add((byte)(value | BlockSize));
            value >>= VarBits;
        }

        output.Add((byte)value);
    }

    /// <summary>Encodes a block.</summary>
    /// <param name="values">The values encoding parameter.</param>
    /// <param name="int32">The int32 encoding parameter.</param>
    /// <param name="output">The output encoding parameter.</param>
    /// <param name="start">The start encoding parameter.</param>
    private static void EncodeBlock(long[] values, bool int32, List<byte> output, int start)
    {
        var count = Math.Min(BlockSize, values.Length - start);
        var deltas = new long[count];
        var min = long.MaxValue;
        for (var i = 0; i < count; i++)
        {
            deltas[i] = Normalize(unchecked(values[start + i] - values[start + i - 1]), int32);
            min = Math.Min(min, deltas[i]);
        }

        Write(output, Zig(min));
        var widths = new int[MiniCount];
        for (var m = 0; m < MiniCount; m++)
        {
            ulong mask = 0;
            for (var j = m * MiniSize; j < Math.Min(count, (m + 1) * MiniSize); j++)
            {
                mask |= unchecked((ulong)(deltas[j] - min));
            }

            widths[m] = WideBits - System.Numerics.BitOperations.LeadingZeroCount(mask);
            output.Add((byte)widths[m]);
        }

        Pack(output, deltas, min, widths, count);
    }

    /// <summary>Packs miniblocks.</summary>
    /// <param name="output">The output encoding parameter.</param>
    /// <param name="deltas">The deltas encoding parameter.</param>
    /// <param name="min">The min encoding parameter.</param>
    /// <param name="widths">The widths encoding parameter.</param>
    /// <param name="count">The count encoding parameter.</param>
    private static void Pack(List<byte> output, long[] deltas, long min, int[] widths, int count)
    {
        for (var m = 0; m * MiniSize < count; m++)
        {
            var packed = new byte[widths[m] * MiniCount];
            for (var j = 0; j < MiniSize; j++)
            {
                var index = (m * MiniSize) + j;
                var value = index < count ? unchecked((ulong)(deltas[index] - min)) : 0;
                for (var bit = 0; bit < widths[m]; bit++)
                {
                    packed[((j * widths[m]) + bit) / ByteBits] |= (byte)(((value >> bit) & 1) << (((j * widths[m]) + bit) % ByteBits));
                }
            }

            output.AddRange(packed);
        }
    }

    /// <summary>Validates dimensions before allocation.</summary>
    /// <param name="block">The block encoding parameter.</param>
    /// <param name="minis">The minis encoding parameter.</param>
    /// <param name="count">The count encoding parameter.</param>
    /// <param name="maximumCount">The maximumCount encoding parameter.</param>
    /// <exception cref="InvalidDataException">Malformed stream.</exception>
    private static void ValidateHeader(ulong block, ulong minis, ulong count, int maximumCount)
    {
        if (block == 0 || block > MaxBlock || block % BlockSize != 0 || minis == 0 || minis > block || block % minis != 0 || (block / minis) % MiniSize != 0 || count > (ulong)maximumCount)
        {
            throw new InvalidDataException("Invalid delta header.");
        }
    }

    /// <summary>Decodes one block.</summary>
    /// <param name="data">The data encoding parameter.</param>
    /// <param name="consumed">The consumed encoding parameter.</param>
    /// <param name="int32">The int32 encoding parameter.</param>
    /// <param name="block">The block encoding parameter.</param>
    /// <param name="minis">The minis encoding parameter.</param>
    /// <param name="result">The result encoding parameter.</param>
    /// <param name="position">The position encoding parameter.</param>
    /// <exception cref="InvalidDataException">Malformed stream.</exception>
    private static void DecodeBlock(ReadOnlySpan<byte> data, ref int consumed, bool int32, ulong block, ulong minis, long[] result, ref int position)
    {
        var min = Unzig(Read(data, ref consumed));
        var widths = new byte[(int)minis];
        for (var m = 0; m < widths.Length; m++)
        {
            widths[m] = Next(data, ref consumed);
            if (widths[m] > (int32 ? MiniSize : WideBits))
            {
                throw new InvalidDataException("Invalid delta width.");
            }
        }

        var perMini = (int)(block / minis);
        for (var m = 0; m < widths.Length && position < result.Length; m++)
        {
            var bytes = perMini * widths[m] / ByteBits;
            if (bytes > data.Length - consumed)
            {
                throw new InvalidDataException("Truncated delta miniblock.");
            }

            DecodeMini(data, consumed, int32, result, ref position, min, (perMini, widths[m]));

            consumed += bytes;
        }
    }

    /// <summary>Unpacks a miniblock.</summary>
    /// <param name="data">The data encoding parameter.</param>
    /// <param name="consumed">The consumed encoding parameter.</param>
    /// <param name="int32">The int32 encoding parameter.</param>
    /// <param name="result">The result encoding parameter.</param>
    /// <param name="position">The position encoding parameter.</param>
    /// <param name="min">The min encoding parameter.</param>
    /// <param name="mini">The mini encoding parameter.</param>
    private static void DecodeMini(ReadOnlySpan<byte> data, int consumed, bool int32, long[] result, ref int position, long min, (int Count, int Width) mini)
    {
        for (var j = 0; j < mini.Count && position < result.Length; j++)
        {
            ulong value = 0;
            for (var bit = 0; bit < mini.Width; bit++)
            {
                var offset = (j * mini.Width) + bit;
                value |= (ulong)((data[consumed + (offset / ByteBits)] >> (offset % ByteBits)) & 1) << bit;
            }

            result[position] = Normalize(unchecked(result[position - 1] + min + (long)value), int32);
            position++;
        }
    }
}
