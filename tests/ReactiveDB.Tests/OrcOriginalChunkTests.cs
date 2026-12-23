// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies original ORC chunks under each supported non-zlib codec.</summary>
public sealed class OrcOriginalChunkTests
{
    /// <summary>Block size.</summary>
    private const int BlockSize = 4;

    /// <summary>Reads a footer split across original chunks.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task ReadsMultipleOriginalChunks(int codec)
    {
        // The two chunks join to the protobuf footer 22 02 08 0C 30 00.
        var metadata = OrcFile.ReadMetadata(FileBytes("0500002202090000080C3000", codec, BlockSize));

        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
    }

    /// <summary>Rejects truncated headers, truncated payloads and oversized original chunks.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <param name="payload">Encoded footer chunks.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(2, "050000220200")]
    [Arguments(4, "050000220200")]
    [Arguments(5, "050000220200")]
    [Arguments(2, "0500002202070000080C")]
    [Arguments(4, "0500002202070000080C")]
    [Arguments(5, "0500002202070000080C")]
    [Arguments(2, "05000022020B0000080C300000")]
    [Arguments(4, "05000022020B0000080C300000")]
    [Arguments(5, "05000022020B0000080C300000")]
    public async Task RejectsInvalidOriginalChunks(int codec, string payload)
    {
        var file = FileBytes(payload, codec, BlockSize);

        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Original and compressed chunks can alternate within the same stream.</summary>
    /// <param name="hex">ORC file with one original block followed by a compressed block.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("4F524305000022020C0000040C080C3000080E1002184006")]
    [Arguments("4F524305000022020A000040080C3000080D1004184006")]
    [Arguments("4F524305000022021A000028B52FFD2004210000080C300008151005184006")]
    public async Task ReadsMixedChunks(string hex)
    {
        var metadata = OrcFile.ReadMetadata(Convert.FromHexString(hex));
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
    }

    /// <summary>Wraps a framed footer in an ORC container.</summary>
    /// <param name="payload">Hexadecimal footer frames.</param>
    /// <param name="codec">ORC compression kind.</param>
    /// <param name="blockSize">Maximum uncompressed chunk size.</param>
    /// <returns>Container bytes.</returns>
    private static byte[] FileBytes(string payload, int codec, byte blockSize)
    {
        var bytes = Convert.FromHexString(payload);
        return [.. "ORC"u8, .. bytes, 0x08, (byte)bytes.Length, 0x10, (byte)codec, 0x18, blockSize, 0x06];
    }
}
