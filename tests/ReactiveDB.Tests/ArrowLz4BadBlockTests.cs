// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed LZ4 frame blocks and incomplete frame trailers.</summary>
public sealed class ArrowLz4BadBlockTests
{
    /// <summary>Magic identifying an LZ4 frame.</summary>
    private const uint Magic = 0x184D2204;

    /// <summary>Version one with independent blocks.</summary>
    private const byte Flags = 0x60;

    /// <summary>Flag enabling block checksums.</summary>
    private const byte BlockChecksum = 0x10;

    /// <summary>Flag enabling the decoded content checksum.</summary>
    private const byte ContentChecksum = 0x04;

    /// <summary>Descriptor selecting the smallest supported block size.</summary>
    private const byte BlockDescriptor = 0x40;

    /// <summary>Maximum block size selected by the descriptor.</summary>
    private const uint BlockSize = 64 * 1024;

    /// <summary>High bit marking a block as uncompressed.</summary>
    private const uint RawBlock = 0x80000000;

    /// <summary>Length of the minimal frame header.</summary>
    private const int HeaderSize = 7;

    /// <summary>First byte in raw block fixtures.</summary>
    private const byte FirstValue = 42;

    /// <summary>Second byte in the overrun fixture.</summary>
    private const byte SecondValue = 43;

    /// <summary>Length of a block exceeding the one-byte output bound.</summary>
    private const uint OverrunLength = 2;

    /// <summary>Rejects every truncation following a valid frame header.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsTruncatedBlockAndEndMarkerAsync()
    {
        var frame = Frame(Flags, RawBlock | 1, [FirstValue]);
        for (var length = HeaderSize; length < frame.Length; length++)
        {
            var truncated = frame[..length];
            await Assert.That(() => ArrowLz4Frame.Decode(truncated, 1)).Throws<FormatException>();
        }
    }

    /// <summary>Accepts empty raw blocks with optional block checksums.</summary>
    /// <param name="flags">Frame flags selecting the checksum behavior.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Flags)]
    [Arguments((byte)(Flags | BlockChecksum))]
    public async Task AcceptsEmptyRawBlockAsync(byte flags) =>
        await Assert.That(ArrowLz4Frame.Decode(Frame(flags, RawBlock, []), 0)).IsEmpty();

    /// <summary>Rejects oversized blocks and truncated block payloads.</summary>
    /// <param name="length">Invalid encoded block length.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(BlockSize + 1)]
    [Arguments(RawBlock | (BlockSize + 1))]
    [Arguments(32U)]
    public async Task RejectsInvalidBlockLengthAsync(uint length) =>
        await Assert.That(() => ArrowLz4Frame.Decode(Frame(Flags, length, [FirstValue]), 1)).Throws<FormatException>();

    /// <summary>Rejects raw blocks exceeding the declared decoded output length.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsRawOutputOverrunAsync() =>
        await Assert.That(static () => ArrowLz4Frame.Decode(Frame(Flags, RawBlock | OverrunLength, [FirstValue, SecondValue]), 1)).Throws<FormatException>();

    /// <summary>Rejects corrupt compressed tokens and literal lengths exceeding the output bound.</summary>
    /// <param name="payload">Malformed compressed block.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("00")]
    [Arguments("F0")]
    [Arguments("10000000")]
    [Arguments("204243")]
    public async Task RejectsCompressedBlockErrorsAsync(string payload)
    {
        var block = Convert.FromHexString(payload);
        await Assert.That(() => ArrowLz4Frame.Decode(Frame(Flags, (uint)block.Length, block), 1)).Throws<FormatException>();
    }

    /// <summary>Rejects an end marker before the expected output has been produced.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDecodedLengthMismatchAsync() =>
        await Assert.That(static () => ArrowLz4Frame.Decode(Frame(Flags, 0, []), 1)).Throws<FormatException>();

    /// <summary>Rejects incorrect checksums and every truncation of their encoded words.</summary>
    /// <param name="checksumFlag">Checksum kind enabled in the header.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(BlockChecksum)]
    [Arguments(ContentChecksum)]
    public async Task RejectsInvalidAndTruncatedChecksumsAsync(byte checksumFlag)
    {
        var frame = Frame((byte)(Flags | checksumFlag), RawBlock | 1, [FirstValue]);
        var checksumOffset = checksumFlag == BlockChecksum ? HeaderSize + sizeof(uint) + 1 : frame.Length - sizeof(uint);
        for (var count = 0; count < sizeof(uint); count++)
        {
            var truncated = frame[..(checksumOffset + count)];
            await Assert.That(() => ArrowLz4Frame.Decode(truncated, 1)).Throws<FormatException>();
        }

        frame[checksumOffset] ^= 1;
        await Assert.That(() => ArrowLz4Frame.Decode(frame, 1)).Throws<FormatException>();
    }

    /// <summary>Rejects appended bytes, including a second complete frame.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsTrailingBytesAndConcatenatedFramesAsync()
    {
        var frame = Frame(Flags, RawBlock | 1, [FirstValue]);
        byte[] trailing = [.. frame, 0];
        byte[] concatenated = [.. frame, .. frame];
        await Assert.That(() => ArrowLz4Frame.Decode(trailing, 1)).Throws<FormatException>();
        await Assert.That(() => ArrowLz4Frame.Decode(concatenated, 1)).Throws<FormatException>();
    }

    /// <summary>Builds a frame with a valid header and optional checksum words.</summary>
    /// <param name="flags">Frame flags.</param>
    /// <param name="length">Encoded block length.</param>
    /// <param name="block">Encoded block bytes.</param>
    /// <returns>Complete test frame.</returns>
    private static byte[] Frame(byte flags, uint length, byte[] block)
    {
        var bytes = new List<byte>();
        AddWord(bytes, Magic);
        byte[] descriptor = [flags, BlockDescriptor];
        bytes.AddRange(descriptor);
        bytes.Add((byte)(XxHash32.HashToUInt32(descriptor) >> 8));
        AddWord(bytes, length);
        bytes.AddRange(block);
        if ((flags & BlockChecksum) != 0)
        {
            AddWord(bytes, XxHash32.HashToUInt32(block));
        }

        AddWord(bytes, 0);
        if ((flags & ContentChecksum) != 0)
        {
            AddWord(bytes, XxHash32.HashToUInt32(block));
        }

        return bytes.ToArray();
    }

    /// <summary>Appends a little endian frame word.</summary>
    /// <param name="bytes">Destination frame bytes.</param>
    /// <param name="value">Word to append.</param>
    private static void AddWord(List<byte> bytes, uint value)
    {
        Span<byte> word = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(word, value);
        bytes.AddRange(word.ToArray());
    }
}
