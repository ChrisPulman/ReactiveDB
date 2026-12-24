// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Hashing;

namespace ReactiveDB.Tests;

/// <summary>Checks linked LZ4 blocks and frame integrity fields.</summary>
public sealed class ArrowLz4LinkedTests
{
    /// <summary>The maximum block size and retained history window.</summary>
    private const int BlockSize = 65_536;

    /// <summary>The number of bytes copied from the preceding block.</summary>
    private const int HistoryMatchLength = 7;

    /// <summary>The byte repeated throughout the history block.</summary>
    private const byte HistoryByte = 65;

    /// <summary>The decoded size of the second block.</summary>
    private const int TailSize = 12;

    /// <summary>Preserves history across a full block with optional integrity fields.</summary>
    /// <param name="raw">Whether the history block is uncompressed.</param>
    /// <param name="contentSize">Whether the frame declares its decoded size.</param>
    /// <param name="checksums">Whether both checksum types are present.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, true)]
    [Arguments(true, false, true)]
    [Arguments(true, true, false)]
    public async Task LinkedBlocksRetainHistory(bool raw, bool contentSize, bool checksums)
    {
        var expected = Expected();
        var actual = ArrowLz4Frame.Decode(Frame(raw, contentSize, checksums, false), expected.Length);
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Prevents independent blocks from referring to a preceding block.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IndependentBlocksRejectPreviousHistory()
    {
        var frame = Frame(true, true, true, true);
        await Assert.That(() => ArrowLz4Frame.Decode(frame, BlockSize + TailSize)).Throws<FormatException>();
    }

    /// <summary>Creates bytes expected from the linked blocks.</summary>
    /// <returns>The decoded content.</returns>
    private static byte[] Expected()
    {
        var bytes = new byte[BlockSize + TailSize];
        bytes.AsSpan(0, BlockSize + HistoryMatchLength).Fill(HistoryByte);
        "abcde"u8.CopyTo(bytes.AsSpan(BlockSize + HistoryMatchLength));
        return bytes;
    }

    /// <summary>Creates a frame whose second block refers back almost 64 KiB.</summary>
    /// <param name="raw">Whether the first block is raw.</param>
    /// <param name="contentSize">Whether to declare the decoded size.</param>
    /// <param name="checksums">Whether to write block and content checksums.</param>
    /// <param name="independent">Whether to prohibit block history.</param>
    /// <returns>The frame bytes.</returns>
    private static byte[] Frame(bool raw, bool contentSize, bool checksums, bool independent)
    {
        const uint magic = 0x184D2204;
        const byte version = 0x40;
        const byte independenceFlag = 0x20;
        const byte blockChecksumFlag = 0x10;
        const byte contentSizeFlag = 0x08;
        const byte contentChecksumFlag = 0x04;
        const byte blockDescriptor = 0x40;
        const uint rawFlag = 0x80000000;
        const int hashShift = 8;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(magic);
        using var descriptor = new MemoryStream();
        using (var header = new BinaryWriter(descriptor, System.Text.Encoding.UTF8, true))
        {
            header.Write((byte)(version | (independent ? independenceFlag : 0) | (checksums ? blockChecksumFlag | contentChecksumFlag : 0) | (contentSize ? contentSizeFlag : 0)));
            header.Write(blockDescriptor);
            if (contentSize)
            {
                header.Write((ulong)(BlockSize + TailSize));
            }
        }

        var headerBytes = descriptor.ToArray();
        writer.Write(headerBytes);
        writer.Write((byte)(XxHash32.HashToUInt32(headerBytes) >> hashShift));
        var first = raw ? Expected()[..BlockSize] : CompressedHistory();
        writer.Write((uint)first.Length | (raw ? rawFlag : 0));
        writer.Write(first);
        if (checksums)
        {
            writer.Write(XxHash32.HashToUInt32(first));
        }

        // A seven-byte match at offset 65535, followed by five required final literals.
        byte[] second = [0x03, 0xff, 0xff, 0x50, 97, 98, 99, 100, 101];
        writer.Write((uint)second.Length);
        writer.Write(second);
        if (checksums)
        {
            writer.Write(XxHash32.HashToUInt32(second));
        }

        writer.Write(0U);
        if (checksums)
        {
            writer.Write(XxHash32.HashToUInt32(Expected()));
        }

        return output.ToArray();
    }

    /// <summary>Encodes a full history block using one literal and an overlapping match.</summary>
    /// <returns>The compressed history block.</returns>
    private static byte[] CompressedHistory()
    {
        const int matchLength = BlockSize - 6;
        const int encodedMatchBase = 19;
        const byte extension = byte.MaxValue;
        using var output = new MemoryStream();
        output.Write([0x1f, HistoryByte, 0x01, 0x00]);
        var remaining = matchLength - encodedMatchBase;
        while (remaining >= extension)
        {
            output.WriteByte(extension);
            remaining -= extension;
        }

        output.WriteByte((byte)remaining);
        output.Write([0x50, HistoryByte, HistoryByte, HistoryByte, HistoryByte, HistoryByte]);
        return output.ToArray();
    }
}
