// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Specification vectors for patched base integer runs.</summary>
public sealed class OrcPatchedTests
{
    /// <summary>Decodes low bits and an independently packed high bit patch.</summary>
    /// <param name="hex">Encoded patched base run.</param>
    /// <param name="first">Expected first value.</param>
    /// <param name="last">Expected patched value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("820300210A18E0", 10L, 14L)]
    [Arguments("820300218A18E0", -10L, -6L)]
    public async Task ReadsPatchedBase(string hex, long first, long last)
    {
        const int integerKind = 4;
        const int valueCount = 4;
        const int directV2 = 2;
        await using var stream = OrcFixture.Single(integerKind, valueCount, Convert.FromHexString(hex), encoding: directV2);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(valueCount);
        await Assert.That(rows[0]["v"]).IsEqualTo((object)first);
        await Assert.That(rows[1]["v"]).IsEqualTo((object)(first + 1));
        const int thirdIndex = 2;
        await Assert.That(rows[thirdIndex]["v"]).IsEqualTo((object)(first + thirdIndex));
        await Assert.That(rows[valueCount - 1]["v"]).IsEqualTo((object)last);
    }

    /// <summary>Rejects truncated payloads, out of range gaps, and invalid patch widths.</summary>
    /// <param name="hex">Malformed run.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("80000000")]
    [Arguments("BE000001")]
    [Arguments("80001701000080000000")]
    [Arguments("800000E10000FF00")]
    [Arguments("80000002000050")]
    [Arguments("8000E0017FFFFFFFFFFFFFFF0040")]
    [Arguments("BC00080100000000000000007FC0")]
    [Arguments("82")]
    [Arguments("8203")]
    [Arguments("820300")]
    [Arguments("82030021")]
    [Arguments("820300210A")]
    [Arguments("820300210A18")]
    [Arguments("820300410A18F0")]
    [Arguments("82031F210A18E0")]
    [Arguments("820400210A18E0")]
    public async Task RejectsMalformedPatchedBase(string hex)
    {
        const int integerKind = 4;
        const int valueCount = 4;
        const int directV2 = 2;
        await using var stream = OrcFixture.Single(integerKind, valueCount, Convert.FromHexString(hex), encoding: directV2);
        await Assert.That(async () => await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Resolves 255-position gaps, including explicit extension entries.</summary>
    /// <param name="header">Run header and zero base.</param>
    /// <param name="patch">Packed gap and patch data.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("80FF00E200", "FF0040")]
    [Arguments("80FF00E100", "FF80")]
    public async Task ReadsLongGaps(string header, string patch)
    {
        const int longKind = 4;
        const int count = 256;
        const int packedBytes = 32;
        const int version = 2;
        const long expected = 2L;
        byte[] data = [.. Convert.FromHexString(header), .. new byte[packedBytes], .. Convert.FromHexString(patch)];
        await using var stream = OrcFixture.Single(longKind, count, data, encoding: version);
        var rows = await OrcFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows[^1]["v"]).IsEqualTo(expected);
    }
}
