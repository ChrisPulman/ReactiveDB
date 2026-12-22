// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies ORC compressed footer and postscript framing.</summary>
public sealed class OrcCompressionTests
{
    /// <summary>Reads an empty structure split across independently framed chunks.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsOriginalChunks()
    {
        var metadata = OrcFile.ReadMetadata(FileBytes("0500002202090000080C3000", 0x40));
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
    }

    /// <summary>Rejects truncated frames, oversized chunks and invalid raw deflate.</summary>
    /// <param name="payload">Encoded footer.</param>
    /// <param name="size">Chunk size.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("00", 1)]
    [Arguments("000000", 1)]
    [Arguments("04000000", 1)]
    [Arguments("0500002202", 1)]
    [Arguments("02000007", 1)]
    [Arguments("02000000", 1)]
    [Arguments("0E000063626060600000", 1)]
    [Arguments("03000000", 0)]
    public async Task RejectsInvalidChunks(string payload, int size)
    {
        var file = FileBytes(payload, (byte)size);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Checks compressed postscript limits.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsHugeCompressionBlock()
    {
        var file = Convert.FromHexString("4F524308001001188180802009");
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Wraps an encoded footer with uncompressed ORC framing.</summary>
    /// <param name="payload">Hexadecimal ORC chunks.</param>
    /// <param name="size">Declared block size.</param>
    /// <returns>Container bytes.</returns>
    private static byte[] FileBytes(string payload, byte size)
    {
        var bytes = Convert.FromHexString(payload);
        return [.. "ORC"u8, .. bytes, 0x08, (byte)bytes.Length, 0x10, 1, 0x18, size, 0x06];
    }
}
