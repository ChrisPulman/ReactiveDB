// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises nested values in compressed ORC streams.</summary>
public sealed class OrcCompressedNestedTests
{
    /// <summary>Element column.</summary>
    private const int ElementColumn = 4;

    /// <summary>List column.</summary>
    private const int ListColumn = 3;

    /// <summary>Item count in each populated collection.</summary>
    private const int PairCount = 2;

    /// <summary>Key column.</summary>
    private const int KeyColumn = 2;

    /// <summary>Reads nested maps and lists, including null and empty values.</summary>
    /// <param name="codec">ORC compression kind.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task ReadsNestedCollectionsAndNulls(int codec)
    {
        const int structKind = 12;
        const int mapKind = 11;
        const int listKind = 10;
        const int intKind = 3;
        const int lengthStream = 2;
        const int rowCount = 3;
        const int firstKey = 7;
        const int secondKey = 9;

        await using var stream = OrcFixture.Create(
            rowCount,
            [(structKind, [1], ["v"]), (mapKind, [KeyColumn, ListColumn], []), (intKind, [], []), (listKind, [ElementColumn], []), (intKind, [], [])],
            [
                (1, 0, [0xff, 0xc0]),
                (1, lengthStream, [0xfe, 0x02, 0x00]),
                (KeyColumn, 1, [0xfe, 0x0e, 0x12]),
                (ListColumn, 0, [0xff, 0x80]),
                (ListColumn, lengthStream, [0xff, 0x02]),
                (ElementColumn, 0, [0xff, 0x80]),
                (ElementColumn, 1, [0xff, 0x0e]),
            ],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0)],
            codec: codec);

        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        var first = (IReadOnlyDictionary<object, object?>)rows[0]["v"]!;
        await Assert.That(first.Count).IsEqualTo(PairCount);
        var list = (object?[])first[firstKey]!;
        await Assert.That(list.Length).IsEqualTo(PairCount);
        await Assert.That(list[0]).IsEqualTo((object)firstKey);
        await Assert.That(list[1]).IsNull();
        await Assert.That(first[secondKey]).IsNull();
        await Assert.That(rows[1].Count).IsEqualTo(1);
        await Assert.That(((IReadOnlyDictionary<object, object?>)rows[1]["v"]!).Count).IsEqualTo(0);
        await Assert.That(rows[2].Count).IsEqualTo(1);
        await Assert.That(rows[2]["v"]).IsNull();
    }
}
