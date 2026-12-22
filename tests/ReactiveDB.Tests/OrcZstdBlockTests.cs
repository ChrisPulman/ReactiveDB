// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises Zstandard-compressed ORC footer blocks.</summary>
public sealed class OrcZstdBlockTests
{
    /// <summary>Zstandard codec.</summary>
    private const int ZstandardCodec = 5;

    /// <summary>Block limit fixture constant.</summary>
    private const int BlockLimit = 64;

    /// <summary>Struct kind fixture constant.</summary>
    private const int StructKind = 12;

    /// <summary>Header length.</summary>
    private const int HeaderLength = 3;

    /// <summary>Reads a compressed footer with an empty STRUCT root.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsCompressedFooter()
    {
        var metadata = OrcFile.ReadMetadata(FileWithFrame(CompressedFooter(), BlockLimit));
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(0);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
        await Assert.That(metadata.Types[0].Kind).IsEqualTo(StructKind);
    }

    /// <summary>Frames without a content size share the enclosing ORC block limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ConcatenatedFrames()
    {
        const byte exact = 6;
        var frames = Convert.FromHexString("28B52FFD00002100002202080C28B52FFD00001100003000");
        var metadata = OrcFile.ReadMetadata(FileWithFrame(frames, exact));
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
        await Assert.That(() => OrcFile.ReadMetadata(FileWithFrame(frames, exact - 1))).Throws<FormatException>();
        await Assert.That(() => OrcFile.ReadMetadata(FileWithFrame([.. frames, 0xff], BlockLimit))).Throws<FormatException>();
    }

    /// <summary>Rejects an invalid frame and a frame truncated within its ORC block.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsCorruptAndTruncatedFrames()
    {
        var frame = CompressedFooter();
        var corrupt = (byte[])frame.Clone();
        corrupt[0] ^= 0xff;
        var corruptFile = FileWithFrame(corrupt, BlockLimit);
        var truncatedFile = FileWithFrame(frame[..^1], BlockLimit);
        await Assert.That(() => OrcFile.ReadMetadata(corruptFile)).Throws<FormatException>();
        await Assert.That(() => OrcFile.ReadMetadata(truncatedFile)).Throws<FormatException>();
    }

    /// <summary>Rejects a frame that expands beyond the declared ORC block size.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOversizedExpansion()
    {
        var file = FileWithFrame(CompressedFooter(), ZstandardCodec);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Compresses independent protobuf bytes for an empty STRUCT footer.</summary>
    /// <returns>Zstandard frame.</returns>
    private static byte[] CompressedFooter()
    {
        using var compressor = new ZstdSharp.Compressor();
        return compressor.Wrap(Convert.FromHexString("2202080C3000")).ToArray();
    }

    /// <summary>Wraps a compressed frame in an ORC block and postscript.</summary>
    /// <param name="frame">Compressed block bytes.</param>
    /// <param name="blockSize">Maximum expanded block size.</param>
    /// <returns>Complete ORC file.</returns>
    private static byte[] FileWithFrame(byte[] frame, byte blockSize)
    {
        var header = frame.Length << 1;
        var footerLength = checked((byte)(frame.Length + HeaderLength));
        return [.. "ORC"u8, (byte)header, (byte)(header >> 8), (byte)(header >> 16), .. frame, 0x08, footerLength, 0x10, ZstandardCodec, 0x18, blockSize, 0x06];
    }
}
