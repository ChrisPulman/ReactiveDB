// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates stripe stream descriptors and column encodings through the public reader.</summary>
public sealed class OrcStripeTests
{
    /// <summary>Struct Kind.</summary>
    private const int StructKind = 12;

    /// <summary>Int Kind.</summary>
    private const int IntKind = 3;

    /// <summary>Rejects stripe footers without an encoding for every column.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsMissingEncoding()
    {
        await using var stream = OrcFixture.Create(1, [(StructKind, [1], ["v"]), (IntKind, [], [])], [(1, 1, [0xff, 0x02])], [(0, 0)]);
        await Assert.That(async () => { await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(); }).Throws<FormatException>();
    }

    /// <summary>Rejects ambiguous duplicate data stream descriptors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsDuplicateStreams()
    {
        byte[] data = [0xff, 0x02];
        await using var stream = OrcFixture.Create(1, [(StructKind, [1], ["v"]), (IntKind, [], [])], [(1, 1, data), (1, 1, data)], [(0, 0), (0, 0)]);
        await Assert.That(async () => { await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(); }).Throws<FormatException>();
    }

    /// <summary>Reads a stripe whose footer and data use ORC compression framing.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsCompressedStripe()
    {
        const int integerKind = 3;
        const int expectedValue = 1;
        await using var stream = OrcFixture.Single(integerKind, 1, [0xff, 0x02], compressed: true);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo((object)expectedValue);
    }
}
