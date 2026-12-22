// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer RLE version two through the public ORC reader.</summary>
public sealed class OrcRleV2Tests
{
    /// <summary>Run Length.</summary>
    private const int RunLength = 3;

    /// <summary>The ORC long type.</summary>
    private const int LongKind = 4;

    /// <summary>The ORC string type.</summary>
    private const int StringKind = 7;

    /// <summary>The direct version two encoding.</summary>
    private const int DirectV2 = 2;

    /// <summary>Checks short repeat, packed direct, and fixed and variable delta vectors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SignedKnownVectors()
    {
        const int directMagnitude = 2;
        const int deltaStart = 10;
        const int decreased = 8;
        const int fixedThird = 6;
        const int fixedLast = 4;
        const int increasingSecond = 12;
        const int increasingThird = 15;
        const int increasingLast = 17;
        const int decreasingThird = 5;
        await Check([0x00, 0x05], [-RunLength, -RunLength, -RunLength]);
        await Check([0x44, 0x03, 0x29, 0xc0], [-1, 1, -directMagnitude, directMagnitude]);
        await Check([0xc0, 0x03, 0x14, 0x03], [deltaStart, decreased, fixedThird, fixedLast]);
        await Check([0xc2, 0x03, 0x14, 0x04, 0xe0], [deltaStart, increasingSecond, increasingThird, increasingLast]);
        await Check([0xc2, 0x03, 0x14, 0x03, 0xe0], [deltaStart, decreased, decreasingThird, RunLength]);
        await Check([0x7e, 0x01, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xfe, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff], [long.MaxValue, long.MinValue]);
    }

    /// <summary>Checks unsigned lengths for all supported run families.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnsignedKnownVectors()
    {
        byte[][] lengths = [[0x00, 0x01], [0x40, 0x02, 0xe0], [0xc0, 0x02, 0x01, 0x00]];
        foreach (var length in lengths)
        {
            await using var stream = OrcFixture.Single(StringKind, RunLength, [0x61, 0x62, 0x63], encoding: DirectV2, lengths: length);
            var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RunLength);
            await Assert.That((string)rows[0]["v"]!).IsEqualTo("a");
            await Assert.That((string)rows[1]["v"]!).IsEqualTo("b");
            await Assert.That((string)rows[2]["v"]!).IsEqualTo("c");
        }
    }

    /// <summary>Rejects missing headers, truncated payloads and runs beyond the declared count.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsMalformedRuns()
    {
        byte[][] invalid =
        [
            [0xc0, 0, 0], [0x40, 0, 0, 0], [], [0x00], [0x38, 0x01], [0x40], [0x7e, 0x00, 0xff], [0xc0], [0xc0, 0x02], [0xc0, 0x02, 0x01], [0xc2, 0x02, 0x01, 0x02], [0x00, 0x01],
        ];
        foreach (var data in invalid)
        {
            await Assert.ThrowsAsync<FormatException>(async () =>
            {
                await using var stream = OrcFixture.Single(LongKind, 1, data, encoding: DirectV2);
                await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
            });
            await Assert.ThrowsAsync<FormatException>(async () =>
            {
                await using var stream = OrcFixture.Single(StringKind, 1, [0x61], encoding: DirectV2, lengths: data);
                await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
            });
        }
    }

    /// <summary>Compares a signed run with its expected values.</summary>
    /// <param name="data">Encoded run.</param>
    /// <param name="expected">Decoded values.</param>
    /// <returns>Completion.</returns>
    private static async Task Check(byte[] data, long[] expected)
    {
        await using var stream = OrcFixture.Single(LongKind, expected.Length, data, encoding: DirectV2);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That((long)rows[index]["v"]!).IsEqualTo(expected[index]);
        }
    }
}
