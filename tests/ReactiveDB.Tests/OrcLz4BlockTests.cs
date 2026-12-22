// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks LZ4 footer framing and bounded expansion.</summary>
public sealed class OrcLz4BlockTests
{
    /// <summary>Rejects incomplete literal runs, invalid distances and oversized matches.</summary>
    /// <param name="encoded">Raw LZ4 chunk.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("20AA")]
    [Arguments("0000")]
    [Arguments("000000")]
    [Arguments("000100")]
    [Arguments("F0")]
    [Arguments("F0FF")]
    [Arguments("1F610100")]
    [Arguments("1F610100FF")]
    [Arguments("10610100")]
    [Arguments("1E61010000")]
    public async Task RejectsInvalidSequence(string encoded)
    {
        const byte blockLimit = 20;
        const byte headerLength = 3;
        var block = Convert.FromHexString(encoded);
        byte[] file = [.. "ORC"u8, (byte)(block.Length << 1), 0, 0, .. block, 0x08, (byte)(block.Length + headerLength), 0x10, 0x04, 0x18, blockLimit, 0x06];
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }
}
