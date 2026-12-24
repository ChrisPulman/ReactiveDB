// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;

namespace ReactiveDB.Tests;

/// <summary>Validates LZ4 frame descriptors before decoding Arrow buffers.</summary>
public sealed class ArrowLz4HeaderTests
{
    /// <summary>LZ4 frame magic in little-endian order.</summary>
    private const uint Magic = 0x184D2204;

    /// <summary>Version one with independent blocks.</summary>
    private const byte DefaultFlags = 0x60;

    /// <summary>Optional content-size flag.</summary>
    private const byte ContentSizeFlag = 0x08;

    /// <summary>Optional dictionary identifier flag.</summary>
    private const byte DictionaryFlag = 0x01;

    /// <summary>64 KiB maximum block size descriptor.</summary>
    private const byte DefaultBlockDescriptor = 0x40;

    /// <summary>Offset at which the frame descriptor begins.</summary>
    private const int DescriptorOffset = sizeof(uint);

    /// <summary>Number of mandatory descriptor bytes before the checksum.</summary>
    private const int DescriptorBytes = 2;

    /// <summary>Number of bits discarded to obtain the header checksum byte.</summary>
    private const int ChecksumShift = 8;

    /// <summary>Rejects a bad byte at each position of the magic number.</summary>
    /// <param name="offset">Byte position within the magic number.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task RejectsBadMagicAsync(int offset)
    {
        var frame = EmptyFrame(DefaultFlags, DefaultBlockDescriptor);
        frame[offset] ^= 1;
        await Assert.That(() => ArrowLz4Frame.Decode(frame, 0)).Throws<FormatException>();
    }

    /// <summary>Rejects unsupported frame versions and the reserved flag bit.</summary>
    /// <param name="flags">Malformed flag byte.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)0x20)]
    [Arguments((byte)0xA0)]
    [Arguments((byte)0xE0)]
    [Arguments((byte)0x62)]
    public async Task RejectsInvalidFlagsAsync(byte flags) =>
        await Assert.That(() => ArrowLz4Frame.Decode(EmptyFrame(flags, DefaultBlockDescriptor), 0)).Throws<FormatException>();

    /// <summary>Rejects reserved descriptor bits and invalid maximum block sizes.</summary>
    /// <param name="descriptor">Malformed block descriptor byte.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)0x00)]
    [Arguments((byte)0x10)]
    [Arguments((byte)0x20)]
    [Arguments((byte)0x30)]
    [Arguments((byte)0x80)]
    [Arguments((byte)0x41)]
    [Arguments((byte)0x42)]
    [Arguments((byte)0x44)]
    [Arguments((byte)0x48)]
    [Arguments((byte)0xC0)]
    public async Task RejectsInvalidBlockDescriptorAsync(byte descriptor) =>
        await Assert.That(() => ArrowLz4Frame.Decode(EmptyFrame(DefaultFlags, descriptor), 0)).Throws<FormatException>();

    /// <summary>Rejects every truncation of the required frame header.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsTruncatedHeaderAsync()
    {
        var frame = EmptyFrame(DefaultFlags, DefaultBlockDescriptor);
        for (var length = 0; length < DescriptorOffset + DescriptorBytes + 1; length++)
        {
            var truncated = frame[..length];
            await Assert.That(() => ArrowLz4Frame.Decode(truncated, 0)).Throws<FormatException>();
        }
    }

    /// <summary>Rejects every truncation of the optional content size and its checksum.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsTruncatedContentSizeAsync()
    {
        var frame = EmptyFrame(DefaultFlags | ContentSizeFlag, DefaultBlockDescriptor, 0);
        for (var length = DescriptorOffset + DescriptorBytes; length < DescriptorOffset + DescriptorBytes + sizeof(ulong) + 1; length++)
        {
            var truncated = frame[..length];
            await Assert.That(() => ArrowLz4Frame.Decode(truncated, 0)).Throws<FormatException>();
        }
    }

    /// <summary>Rejects a declared content size different from the Arrow buffer size.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsContentSizeMismatchAsync() =>
        await Assert.That(static () => ArrowLz4Frame.Decode(EmptyFrame(DefaultFlags | ContentSizeFlag, DefaultBlockDescriptor, 1), 0)).Throws<FormatException>();

    /// <summary>Rejects a header checksum altered independently of the descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsBadHeaderChecksumAsync()
    {
        var frame = EmptyFrame(DefaultFlags, DefaultBlockDescriptor);
        frame[DescriptorOffset + DescriptorBytes] ^= 1;
        await Assert.That(() => ArrowLz4Frame.Decode(frame, 0)).Throws<FormatException>();
    }

    /// <summary>Reports dictionary frames as unsupported even with a complete descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDictionaryFrameAsync() =>
        await Assert.That(static () => ArrowLz4Frame.Decode(EmptyFrame(DefaultFlags | DictionaryFlag, DefaultBlockDescriptor), 0)).Throws<NotSupportedException>();

    /// <summary>Accepts all defined maximum block sizes with or without an explicit empty content size.</summary>
    /// <param name="descriptor">Valid maximum block size descriptor.</param>
    /// <param name="hasContentSize">Whether the optional content size is present.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments((byte)0x40, false)]
    [Arguments((byte)0x50, false)]
    [Arguments((byte)0x60, false)]
    [Arguments((byte)0x70, false)]
    [Arguments((byte)0x40, true)]
    [Arguments((byte)0x50, true)]
    [Arguments((byte)0x60, true)]
    [Arguments((byte)0x70, true)]
    public async Task ReadsValidEmptyFrameAsync(byte descriptor, bool hasContentSize)
    {
        var flags = hasContentSize ? (byte)(DefaultFlags | ContentSizeFlag) : DefaultFlags;
        var result = ArrowLz4Frame.Decode(EmptyFrame(flags, descriptor, hasContentSize ? 0UL : null), 0);
        await Assert.That(result.Length).IsEqualTo(0);
    }

    /// <summary>Builds a complete empty frame with an independently calculated descriptor checksum.</summary>
    /// <param name="flags">Frame flags.</param>
    /// <param name="descriptor">Block size descriptor.</param>
    /// <param name="contentSize">Optional uncompressed size.</param>
    /// <returns>Frame bytes including the end marker.</returns>
    private static byte[] EmptyFrame(byte flags, byte descriptor, ulong? contentSize = null)
    {
        var descriptorLength = DescriptorBytes + (contentSize.HasValue ? sizeof(ulong) : 0) + ((flags & DictionaryFlag) != 0 ? sizeof(uint) : 0);
        var frame = new byte[DescriptorOffset + descriptorLength + 1 + sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, Magic);
        frame[DescriptorOffset] = flags;
        frame[DescriptorOffset + 1] = descriptor;
        if (contentSize.HasValue)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(DescriptorOffset + DescriptorBytes), contentSize.Value);
        }

        frame[DescriptorOffset + descriptorLength] = (byte)(XxHash32.HashToUInt32(frame.AsSpan(DescriptorOffset, descriptorLength)) >> ChecksumShift);
        return frame;
    }
}
