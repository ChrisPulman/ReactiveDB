// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed ORC text streams.</summary>
public sealed class OrcCompressedTextTests
{
    /// <summary>Direct text row count.</summary>
    private const int RowCount = 3;

    /// <summary>Cat bytes.</summary>
    private const int CatBytes = 3;

    /// <summary>Accent bytes.</summary>
    private const int AccentBytes = 2;

    /// <summary>Dictionary length.</summary>
    private const int DictionaryLength = 5;

    /// <summary>String kind.</summary>
    private const int StringKind = 7;

    /// <summary>Reads UTF-8 direct values from each supported codec.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task DirectText(int codec)
    {
        // Three literal lengths: one, two and three UTF-8 bytes.
        await using var stream = OrcFixture.Single(StringKind, RowCount, [0x61, 0xc3, 0xa9, 0xe7, 0x8c, 0xab], lengths: [0xfd, 1, AccentBytes, CatBytes], codec: codec);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo("a");
        await Assert.That(rows[1]["v"]).IsEqualTo("é");
        await Assert.That(rows[2]["v"]).IsEqualTo("猫");
    }

    /// <summary>Reads a UTF-8 dictionary entry from each supported codec.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task DictionaryText(int codec)
    {
        await using var stream = OrcFixture.DictionaryColumn(StringKind, 1, [0xff, 0], [0xff, DictionaryLength], [0xc3, 0xa9, 0xe7, 0x8c, 0xab], codec: codec);
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo("é猫");
    }
}
