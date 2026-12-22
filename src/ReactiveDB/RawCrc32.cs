// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes reflected IEEE CRC32 checksums for raw bytes.</summary>
internal static class RawCrc32
{
    /// <summary>Number of bits per byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Reflected CRC remainders.</summary>
    private static readonly uint[] CrcTable = BuildTable();

    /// <summary>Computes the reflected IEEE CRC32.</summary>
    /// <param name="data">Bytes to checksum.</param>
    /// <param name="token">Block cancellation.</param>
    /// <returns>CRC32.</returns>
    internal static uint Checksum(ReadOnlySpan<byte> data, CancellationToken token = default)
    {
        var crc = uint.MaxValue;
        const int chunkSize = 16_384;
        while (!data.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(data.Length, chunkSize);
            foreach (var value in data[..count])
            {
                crc = (crc >> ByteBits) ^ CrcTable[(byte)(crc ^ value)];
            }

            data = data[count..];
        }

        return ~crc;
    }

    /// <summary>Builds the reflected IEEE CRC lookup table.</summary>
    /// <returns>One remainder per byte.</returns>
    private static uint[] BuildTable()
    {
        const uint polynomial = 0xEDB88320U;
        var table = new uint[byte.MaxValue + 1];
        for (var i = 0; i < table.Length; i++)
        {
            var crc = (uint)i;
            for (var bit = 0; bit < ByteBits; bit++)
            {
                crc = (crc >> 1) ^ (polynomial & (uint)-(int)(crc & 1));
            }

            table[i] = crc;
        }

        return table;
    }
}
