// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical entries streamed from explicit SQLite indexes.</summary>
public sealed class SqliteAccessIndexTests
{
    /// <summary>Checks key order and the rowid suffix for repeated index keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsExplicitIndexKeysWithRowidSuffixes()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var entries = new List<IReadOnlyList<object?>>();
        await foreach (var entry in snapshot.ReadIndexAsync("IX_CATEGORY", CancellationToken.None))
        {
            entries.Add(entry);
        }

        const int expectedCount = 3;
        const int physicalColumns = 2;
        const long secondRowid = 2;
        const long thirdRowid = 3;
        await Assert.That(entries.Count).IsEqualTo(expectedCount);
        foreach (var entry in entries)
        {
            await Assert.That(entry.Count).IsEqualTo(physicalColumns);
        }

        await Assert.That(entries[0][0]).IsNotEqualTo("same");
        await Assert.That(entries[0][1]).IsEqualTo(thirdRowid);
        await Assert.That(entries[1][0]).IsEqualTo("same");
        await Assert.That(entries[1][1]).IsEqualTo(1L);
        await Assert.That(entries[2][0]).IsEqualTo("same");
        await Assert.That(entries[2][1]).IsEqualTo(secondRowid);
    }

    /// <summary>Early disposal releases the cursor and a fresh scan sees every expression key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpressionIndexReplaysAfterFirstKey()
    {
        const string index = "idx_expression";
        const int count = 2;
        await using var stream = new MemoryStream(SqliteSkippedIndexTests.Fixture());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var entries = snapshot.ReadIndexAsync(index, CancellationToken.None);
        var first = await entries.FirstAsync();
        var replay = await entries.ToArrayAsync();
        await Assert.That(replay.Length).IsEqualTo(count);
        await Assert.That(replay[0][0]).IsEqualTo(first[0]);
        await Assert.That(replay[0][1]).IsEqualTo(first[1]);
    }

    /// <summary>Rejects an index that points to the catalog itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCatalogAsIndexRoot()
    {
        var bytes = SqliteImportCatalogTests.Catalog(("index", "bad", true));
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadIndexAsync("bad", CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Links the operation and enumeration tokens through the physical index scan.</summary>
    /// <param name="cancelRead">Cancel the operation instead of the enumerator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancelAfterFirstEntry(bool cancelRead)
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var read = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var entries = snapshot.ReadIndexAsync("ix_category", read.Token);
        await using (var cursor = entries.GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await (cancelRead ? read : enumeration).CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        using var replay = new CancellationTokenSource();
        var rows = await snapshot.ReadIndexAsync("ix_category", replay.Token).ToArrayAsync(read.Token.IsCancellationRequested ? enumeration.Token : read.Token);
        const int expected = 3;
        await Assert.That(rows.Length).IsEqualTo(expected);
    }
}
