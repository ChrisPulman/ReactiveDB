// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads handcrafted raw LZ4 blocks in ORC file footers.</summary>
public sealed class OrcLz4FooterTests
{
    /// <summary>Long name length fixture constant.</summary>
    private const int LongNameLength = 300;

    /// <summary>Struct kind fixture constant.</summary>
    private const int StructKind = 12;

    /// <summary>Third fixture constant.</summary>
    private const int Third = 3;

    /// <summary>Second fixture constant.</summary>
    private const int Second = 2;

    /// <summary>Continuation fixture constant.</summary>
    private const int Continuation = 128;

    /// <summary>Varint mask fixture constant.</summary>
    private const int VarintMask = 127;

    /// <summary>Short name length fixture constant.</summary>
    private const int ShortNameLength = 10;

    /// <summary>Expands an overlapping match with a one-byte offset.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsOverlappingMatch()
    {
        // Root struct has one ten-character field name, followed by its int child.
        byte[] block = [0x95, 0x22, 0x10, 0x08, 0x0C, 0x10, 0x01, 0x1A, 0x0A, 0x61, 0x01, 0x00, 0x60, 0x22, 0x02, 0x08, 0x03, 0x30, 0x00];
        await VerifyName(block, ShortNameLength);
    }

    /// <summary>Expands a match length encoded with multiple extension bytes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsExtendedMatchLength()
    {
        // Eleven literals include the first 'a'; the 299-byte match repeats it.
        byte[] block = [0xBF, 0x22, 0xB3, 0x02, 0x08, 0x0C, 0x10, 0x01, 0x1A, 0xAC, 0x02, 0x61, 0x01, 0x00, 0xFF, 0x19, 0x60, 0x22, 0x02, 0x08, 0x03, 0x30, 0x00];
        await VerifyName(block, LongNameLength);
    }

    /// <summary>Reads a literal run encoded with multiple extension bytes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsExtendedLiteralLength()
    {
        // The 316 literals consist of a 300-character field name and its schema.
        byte[] block = [0xF0, 0xFF, 0x2E, 0x22, 0xB3, 0x02, 0x08, 0x0C, 0x10, 0x01, 0x1A, 0xAC, 0x02, .. Enumerable.Repeat((byte)0x61, LongNameLength), 0x22, 0x02, 0x08, 0x03, 0x30, 0x00];
        await VerifyName(block, LongNameLength);
    }

    /// <summary>Wraps a raw LZ4 block in ORC framing and checks its decoded schema.</summary>
    /// <param name="block">Raw LZ4 bytes.</param>
    /// <param name="nameLength">Expected field name length.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyName(byte[] block, int nameLength)
    {
        var header = block.Length << 1;
        var footerLength = block.Length + Third;
        await using var postscript = new MemoryStream();
        postscript.WriteByte(0x08);
        WriteVarint(postscript, footerLength);
        postscript.Write([0x10, 0x04, 0x18, 0x80, 0x04]); // LZ4; 512-byte block limit.
        byte[] file = [0x4F, 0x52, 0x43, (byte)header, (byte)(header >> 8), (byte)(header >> 16), .. block, .. postscript.ToArray(), (byte)postscript.Length];

        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(Second);
        await Assert.That(metadata.Types[0].Kind).IsEqualTo(StructKind);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo(new('a', nameLength));
        await Assert.That(metadata.Types[1].Kind).IsEqualTo(Third);
    }

    /// <summary>Writes a non-negative protobuf integer.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="value">Value to write.</param>
    private static void WriteVarint(Stream stream, int value)
    {
        while (value >= Continuation)
        {
            stream.WriteByte((byte)((value & VarintMask) | Continuation));
            value >>= 7;
        }

        stream.WriteByte((byte)value);
    }
}
