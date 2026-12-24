// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes bounded LZ4 frames for Arrow buffers.</summary>
internal static partial class ArrowLz4Frame
{
    /// <summary>The standard LZ4 frame magic.</summary>
    private const uint WriteMagic = 0x184D2204;

    /// <summary>Version one, independent blocks, and a content checksum.</summary>
    private const byte WriteFlags = 0x64;

    /// <summary>The descriptor for blocks of at most four mebibytes.</summary>
    private const byte WriteBlockDescriptor = 0x70;

    /// <summary>The largest independent block.</summary>
    private const int WriteBlockMaximum = 4 * 1024 * 1024;

    /// <summary>The frame header byte count without optional fields.</summary>
    private const int WriteHeaderLength = 7;

    /// <summary>The size of a block length or checksum field.</summary>
    private const int WriteFieldLength = sizeof(uint);

    /// <summary>The end marker and content checksum byte count.</summary>
    private const int WriteFooterLength = 2 * WriteFieldLength;

    /// <summary>The bit indicating an uncompressed block.</summary>
    private const uint WriteRawBlockFlag = 0x80000000;

    /// <summary>The offset of the frame descriptor.</summary>
    private const int WriteDescriptorOffset = WriteFieldLength;

    /// <summary>The byte count covered by the header checksum.</summary>
    private const int WriteDescriptorLength = 2;

    /// <summary>The shift selecting the header checksum byte.</summary>
    private const int WriteChecksumShift = 8;

    /// <summary>Encodes independent blocks without allocating managed buffers.</summary>
    /// <param name="source">The uncompressed content.</param>
    /// <param name="destination">Storage with at least the source byte count.</param>
    /// <returns>The frame byte count, or the source byte count when raw storage is preferable.</returns>
    /// <remarks>When raw storage is preferable, destination contents are unspecified.</remarks>
    internal static int Encode(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (destination.Length < source.Length || source.Length <= WriteHeaderLength + WriteFieldLength + WriteFooterLength)
        {
            return source.Length;
        }

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(destination, WriteMagic);
        destination[WriteDescriptorOffset] = WriteFlags;
        destination[WriteDescriptorOffset + 1] = WriteBlockDescriptor;
        destination[WriteHeaderLength - 1] = (byte)(System.IO.Hashing.XxHash32.HashToUInt32(destination.Slice(WriteDescriptorOffset, WriteDescriptorLength)) >> WriteChecksumShift);
        var written = WriteHeaderLength;
        var consumed = 0;
        while (consumed < source.Length)
        {
            var available = destination.Length - written - WriteFieldLength - WriteFooterLength;
            if (available <= 0)
            {
                return source.Length;
            }

            var blockLength = Math.Min(WriteBlockMaximum, source.Length - consumed);
            var block = source.Slice(consumed, blockLength);
            var payload = destination.Slice(written + WriteFieldLength, available);
            var encodedLength = K4os.Compression.LZ4.LZ4Codec.Encode(block, payload);
            uint blockHeader;
            if (encodedLength > 0 && encodedLength < blockLength)
            {
                blockHeader = (uint)encodedLength;
            }
            else
            {
                if (blockLength > available)
                {
                    return source.Length;
                }

                block.CopyTo(payload);
                encodedLength = blockLength;
                blockHeader = (uint)blockLength | WriteRawBlockFlag;
            }

            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(written, WriteFieldLength), blockHeader);
            written += WriteFieldLength + encodedLength;
            consumed += blockLength;
        }

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(written, WriteFieldLength), 0);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(written + WriteFieldLength, WriteFieldLength), System.IO.Hashing.XxHash32.HashToUInt32(source));
        written += WriteFooterLength;
        return written < source.Length ? written : source.Length;
    }
}
