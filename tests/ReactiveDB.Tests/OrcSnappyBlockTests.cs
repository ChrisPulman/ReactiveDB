// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks raw Snappy blocks in ORC footer framing.</summary>
public sealed class OrcSnappyBlockTests
{
    /// <summary>Snappy codec.</summary>
    private const int SnappyCodec = 2;

    /// <summary>Header length.</summary>
    private const int HeaderLength = 3;

    /// <summary>Reads a Snappy literal containing an empty struct footer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsSnappyFooter()
    {
        var metadata = OrcFile.ReadMetadata(FileBytes("06142202080C3000"));
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
    }

    /// <summary>Rejects malformed raw Snappy blocks inside a valid ORC frame.</summary>
    /// <param name="payload">Hexadecimal raw Snappy block.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("80")]
    [Arguments("8080808010")]
    [Arguments("8080808080")]
    [Arguments("41")]
    [Arguments("01")]
    [Arguments("000041")]
    [Arguments("01044142")]
    [Arguments("0100")]
    [Arguments("01F0")]
    [Arguments("01F400")]
    [Arguments("01F80000")]
    [Arguments("01FC000000")]
    [Arguments("01FCFFFFFFFF")]
    [Arguments("0101")]
    [Arguments("010200")]
    [Arguments("0103000000")]
    [Arguments("01020000")]
    [Arguments("01020100")]
    [Arguments("0200410E0100")]
    [Arguments("020041020200")]
    [Arguments("0200410300000080")]
    public async Task RejectsMalformedSnappyBlock(string payload)
    {
        var file = FileBytes(payload);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Wraps one compressed block in an ORC footer and postscript.</summary>
    /// <param name="payload">Hexadecimal raw Snappy block.</param>
    /// <returns>Complete ORC file bytes.</returns>
    private static byte[] FileBytes(string payload)
    {
        var block = Convert.FromHexString(payload);
        return [.. "ORC"u8, (byte)(block.Length << 1), 0, 0, .. block, 0x08, (byte)(block.Length + HeaderLength), 0x10, SnappyCodec, 0x18, 0x40, 0x06];
    }
}
