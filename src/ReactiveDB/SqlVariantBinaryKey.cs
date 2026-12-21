// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Writes prefix-free, ordinal scalar comparison keys within a category.</summary>
internal static class SqlVariantBinaryKey
{
    /// <summary>Appends a scalar payload in its comparison order.</summary>
    /// <param name="writer">Destination buffer.</param>
    /// <param name="value">Supported frozen scalar.</param>
    /// <exception cref="ArgumentException">The scalar type is unsupported.</exception>
    internal static void Write(ArrayBufferWriter<byte> writer, object value)
    {
        switch (value)
        {
            case string text:
            {
                foreach (var character in text)
                {
                    WriteByte(writer, (byte)(character >> 8));
                    WriteByte(writer, (byte)character);
                }

                writer.Write<byte>([0]);
                break;
            }

            case Blob blob:
            {
                WriteBytes(writer, blob.Bytes);
                break;
            }

            case BitString bits:
            {
                WriteBytes(writer, bits.Bytes);
                BinaryPrimitives.WriteInt32BigEndian(writer.GetSpan(sizeof(int)), bits.Length);
                writer.Advance(sizeof(int));
                break;
            }

            case bool boolean:
            {
                writer.Write([(byte)(boolean ? 1 : 0)]);
                break;
            }

            case Guid guid:
            {
                const int width = 16;
                _ = guid.TryWriteBytes(writer.GetSpan(width), bigEndian: true, out var written);
                writer.Advance(written);
                break;
            }

            default:
                throw new ArgumentException("Unsupported binary scalar key type.", nameof(value));
        }
    }

    /// <summary>Writes a terminated sequence of escaped bytes.</summary>
    /// <param name="writer">Destination buffer.</param>
    /// <param name="bytes">Ordered payload.</param>
    private static void WriteBytes(ArrayBufferWriter<byte> writer, ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            WriteByte(writer, value);
        }

        writer.Write<byte>([0]);
    }

    /// <summary>Writes a byte with a nonzero continuation marker.</summary>
    /// <param name="writer">Destination buffer.</param>
    /// <param name="value">Payload byte.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void WriteByte(ArrayBufferWriter<byte> writer, byte value) => writer.Write<byte>([1, value]);
}
