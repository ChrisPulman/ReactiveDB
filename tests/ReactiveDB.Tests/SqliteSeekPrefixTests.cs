// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks prefix seeks over physical SQLite index records.</summary>
public sealed class SqliteSeekPrefixTests
{
    /// <summary>Source index.</summary>
    private const string IndexName = "ix_category";

    /// <summary>Number of physical fields in the category index.</summary>
    private const int KeyWidth = 2;

    /// <summary>Number of records with the repeated category.</summary>
    private const int DuplicateCount = 2;

    /// <summary>Second matching rowid.</summary>
    private const long SecondRowId = 2L;

    /// <summary>Streams all duplicate keys in physical order using a case-insensitive index name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PrefixReturnsDuplicatePhysicalKeys()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await Collect(snapshot.SeekIndexAsync("IX_CATEGORY", ["same"], CancellationToken.None));

        await Assert.That(rows.Count).IsEqualTo(DuplicateCount);
        await Assert.That(rows[0].Count).IsEqualTo(KeyWidth);
        await Assert.That(rows[0][0]).IsEqualTo("same");
        await Assert.That(rows[0][1]).IsEqualTo(1L);
        await Assert.That(rows[1].Count).IsEqualTo(KeyWidth);
        await Assert.That(rows[1][0]).IsEqualTo("same");
        await Assert.That(rows[1][1]).IsEqualTo(SecondRowId);
    }

    /// <summary>Rejects absent keys and text variants.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeekRequiresExactBinaryPrefix()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That((await Collect(snapshot.SeekIndexAsync(IndexName, ["SAME"], CancellationToken.None))).Count).IsEqualTo(0);
        await Assert.That((await Collect(snapshot.SeekIndexAsync(IndexName, ["sam"], CancellationToken.None))).Count).IsEqualTo(0);
        await Assert.That((await Collect(snapshot.SeekIndexAsync(IndexName, ["sameness"], CancellationToken.None))).Count).IsEqualTo(0);
        await Assert.That((await Collect(snapshot.SeekIndexAsync(IndexName, ["missing"], CancellationToken.None))).Count).IsEqualTo(0);
    }

    /// <summary>Collects the streamed physical index records.</summary>
    /// <param name="source">The records to collect.</param>
    /// <returns>The records in traversal order.</returns>
    private static async Task<List<IReadOnlyList<object?>>> Collect(IAsyncEnumerable<IReadOnlyList<object?>> source)
    {
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in source)
        {
            rows.Add(row);
        }

        return rows;
    }
}
