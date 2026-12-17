// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes delta length and prefix compressed physical byte arrays.</summary>
internal static class ParquetDeltaBytes
{
    /// <summary>Maximum reconstructed allocation.</summary>
    private const int MaximumBytes = 67_108_864;

    /// <summary>Decodes bounded byte array values.</summary>
    /// <param name="type">Physical type.</param>
    /// <param name="data">Encoded bytes.</param>
    /// <param name="count">Expected count.</param>
    /// <param name="width">Fixed width.</param>
    /// <param name="prefixEncoded">Whether prefixes precede lengths.</param>
    /// <returns>Physical byte arrays.</returns>
    /// <exception cref="FormatException">Malformed encoded data.</exception>
    internal static object[] Decode(string type, byte[] data, int count, int width, bool prefixEncoded)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var fixedWidth = type == "FIXED_LEN_BYTE_ARRAY";
        if (type != "BYTE_ARRAY" && !(prefixEncoded && fixedWidth && width > 0))
        {
            throw new FormatException("Invalid delta byte array physical type.");
        }

        var offset = 0;
        var prefixes = prefixEncoded ? ParquetDeltaBinary.Decode(data, out offset, true, count) : null;
        var lengths = ParquetDeltaBinary.DecodeSpan(data.AsSpan(offset), out var consumed, true, count);
        offset += consumed;
        if ((prefixes is not null && prefixes.Length != count) || lengths.Length != count)
        {
            throw new FormatException("Delta byte array count mismatch.");
        }

        return Reconstruct(data, count, width, fixedWidth, prefixes, lengths, offset);
    }

    /// <summary>Reconstructs bounded physical values.</summary>
    /// <param name="data">The data input.</param>
    /// <param name="count">The count input.</param>
    /// <param name="width">The width input.</param>
    /// <param name="fixedWidth">The fixedWidth input.</param>
    /// <param name="prefixes">The prefixes input.</param>
    /// <param name="lengths">The lengths input.</param>
    /// <param name="offset">The offset input.</param>
    /// <returns>Physical values.</returns>
    /// <exception cref="FormatException">Invalid lengths.</exception>
    private static object[] Reconstruct(byte[] data, int count, int width, bool fixedWidth, long[]? prefixes, long[] lengths, int offset)
    {
        var result = new object[count];
        byte[] previous = [];
        long total = 0;
        for (var i = 0; i < count; i++)
        {
            var prefix = prefixes?[i] ?? 0;
            var length = lengths[i];
            var size = prefix + length;
            total += size;
            if (!Fits(prefix, previous.Length) || !Fits(length, data.Length - offset) || total > MaximumBytes || (fixedWidth && size != width))
            {
                throw new FormatException("Invalid delta byte array length or prefix.");
            }

            var value = new byte[(int)size];
            previous.AsSpan(0, (int)prefix).CopyTo(value);
            data.AsSpan(offset, (int)length).CopyTo(value.AsSpan((int)prefix));
            offset += (int)length;
            result[i] = value;
            previous = value;
        }

        if (offset != data.Length)
        {
            throw new FormatException("Trailing delta byte array data.");
        }

        return result;
    }

    /// <summary>Checks that a prefix or suffix fits the available buffer.</summary>
    /// <param name="length">Declared byte count.</param>
    /// <param name="available">Remaining source bytes.</param>
    /// <returns>Whether the range is valid.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Fits(long length, int available) => length >= 0 && length <= available;
}
