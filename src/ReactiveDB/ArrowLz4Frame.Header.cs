// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;

namespace ReactiveDB;

/// <summary>Reads and writes LZ4 frames for Arrow IPC buffers.</summary>
internal static partial class ArrowLz4Frame
{
    /// <summary>Standard LZ4 frame magic number.</summary>
    private const uint HeaderMagic = 0x184D2204;

    /// <summary>Size of the magic number.</summary>
    private const int HeaderMagicSize = 4;

    /// <summary>Minimum size including descriptor and checksum.</summary>
    private const int HeaderMinimumSize = 7;

    /// <summary>Number of mandatory descriptor bytes.</summary>
    private const int HeaderDescriptorSize = 2;

    /// <summary>Size of the descriptor checksum.</summary>
    private const int HeaderChecksumSize = 1;

    /// <summary>Version field mask.</summary>
    private const byte HeaderVersionMask = 0xC0;

    /// <summary>Supported version field value.</summary>
    private const byte HeaderVersion = 0x40;

    /// <summary>Independent block flag.</summary>
    private const byte HeaderIndependentFlag = 0x20;

    /// <summary>Block checksum flag.</summary>
    private const byte HeaderBlockChecksumFlag = 0x10;

    /// <summary>Content size flag.</summary>
    private const byte HeaderContentSizeFlag = 0x08;

    /// <summary>Content checksum flag.</summary>
    private const byte HeaderContentChecksumFlag = 0x04;

    /// <summary>Reserved FLG bit.</summary>
    private const byte HeaderReservedFlag = 0x02;

    /// <summary>Dictionary identifier flag.</summary>
    private const byte HeaderDictionaryFlag = 0x01;

    /// <summary>Reserved BD bits.</summary>
    private const byte HeaderBlockReservedMask = 0x8F;

    /// <summary>Block maximum size field mask.</summary>
    private const byte HeaderBlockSizeMask = 0x70;

    /// <summary>Block maximum size field shift.</summary>
    private const int HeaderBlockSizeShift = 4;

    /// <summary>Block size code for 64 KiB.</summary>
    private const int HeaderBlock64KiBCode = 4;

    /// <summary>Block size code for 256 KiB.</summary>
    private const int HeaderBlock256KiBCode = 5;

    /// <summary>Block size code for 1 MiB.</summary>
    private const int HeaderBlock1MiBCode = 6;

    /// <summary>Block size code for 4 MiB.</summary>
    private const int HeaderBlock4MiBCode = 7;

    /// <summary>Maximum block size for code 4.</summary>
    private const int HeaderBlock64KiB = 64 * 1024;

    /// <summary>Maximum block size for code 5.</summary>
    private const int HeaderBlock256KiB = 256 * 1024;

    /// <summary>Maximum block size for code 6.</summary>
    private const int HeaderBlock1MiB = 1024 * 1024;

    /// <summary>Maximum block size for code 7.</summary>
    private const int HeaderBlock4MiB = 4 * 1024 * 1024;

    /// <summary>Optional content size field length.</summary>
    private const int HeaderContentSizeLength = 8;

    /// <summary>Shift used to select the frame descriptor checksum byte.</summary>
    private const int HeaderChecksumShift = 8;

    /// <summary>Mask used to select the frame descriptor checksum byte.</summary>
    private const uint HeaderChecksumMask = 0xFF;

    /// <summary>Reads and validates an LZ4 frame header.</summary>
    /// <param name="source">Complete frame bytes.</param>
    /// <param name="size">Expected uncompressed content size.</param>
    /// <returns>The first block offset, maximum block size, and enabled flags.</returns>
    /// <exception cref="FormatException">The header is malformed or disagrees with the expected size.</exception>
    /// <exception cref="NotSupportedException">The header requests a dictionary.</exception>
    private static (int Offset, int BlockSize, bool Independent, bool BlockChecksum, bool ContentChecksum) ReadHeader(ReadOnlySpan<byte> source, int size)
    {
        if (source.Length < HeaderMinimumSize || BinaryPrimitives.ReadUInt32LittleEndian(source) != HeaderMagic)
        {
            throw new FormatException("Invalid or truncated LZ4 frame header.");
        }

        var flags = source[HeaderMagicSize];
        var descriptor = source[HeaderMagicSize + HeaderChecksumSize];
        if ((flags & HeaderVersionMask) != HeaderVersion || (flags & HeaderReservedFlag) != 0 || (descriptor & HeaderBlockReservedMask) != 0)
        {
            throw new FormatException("Invalid LZ4 frame descriptor.");
        }

        var blockSize = ReadHeaderBlockSize(descriptor);

        if ((flags & HeaderDictionaryFlag) != 0)
        {
            throw new NotSupportedException("LZ4 frame dictionaries are not supported.");
        }

        var offset = ReadHeaderContentEnd(source, flags, size);
        var checksum = (byte)((XxHash32.HashToUInt32(source.Slice(HeaderMagicSize, offset - HeaderMagicSize)) >> HeaderChecksumShift) & HeaderChecksumMask);
        if (source[offset] != checksum)
        {
            throw new FormatException("Invalid LZ4 frame header checksum.");
        }

        return (offset + HeaderChecksumSize, blockSize, (flags & HeaderIndependentFlag) != 0, (flags & HeaderBlockChecksumFlag) != 0, (flags & HeaderContentChecksumFlag) != 0);
    }

    /// <summary>Reads the maximum block size encoded in the descriptor.</summary>
    /// <param name="descriptor">The block descriptor byte.</param>
    /// <returns>The maximum uncompressed block size.</returns>
    /// <exception cref="FormatException">The block size code is invalid.</exception>
    private static int ReadHeaderBlockSize(byte descriptor) => ((descriptor & HeaderBlockSizeMask) >> HeaderBlockSizeShift) switch
    {
        HeaderBlock64KiBCode => HeaderBlock64KiB,
        HeaderBlock256KiBCode => HeaderBlock256KiB,
        HeaderBlock1MiBCode => HeaderBlock1MiB,
        HeaderBlock4MiBCode => HeaderBlock4MiB,
        _ => throw new FormatException("Invalid LZ4 frame block size."),
    };

    /// <summary>Validates the optional content size and locates the header checksum.</summary>
    /// <param name="source">Complete frame bytes.</param>
    /// <param name="flags">The frame flags.</param>
    /// <param name="size">Expected uncompressed content size.</param>
    /// <returns>The checksum offset.</returns>
    /// <exception cref="FormatException">The content size is truncated or disagrees with the expected size.</exception>
    private static int ReadHeaderContentEnd(ReadOnlySpan<byte> source, byte flags, int size)
    {
        var offset = HeaderMagicSize + HeaderDescriptorSize;
        if ((flags & HeaderContentSizeFlag) != 0)
        {
            if (source.Length - offset < HeaderContentSizeLength + HeaderChecksumSize)
            {
                throw new FormatException("Truncated LZ4 frame content size.");
            }

            var contentSize = BinaryPrimitives.ReadUInt64LittleEndian(source.Slice(offset, HeaderContentSizeLength));
            if (contentSize != (ulong)size)
            {
                throw new FormatException("LZ4 frame content size does not match the expected size.");
            }

            offset += HeaderContentSizeLength;
        }

        return offset;
    }
}
