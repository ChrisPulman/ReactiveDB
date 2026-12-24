// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks index-to-table navigation for both storage types.</summary>
public sealed class SqliteNamedSecondaryTests
{
    /// <summary>Catalog type for indexes.</summary>
    private const string IndexType = "index";

    /// <summary>Catalog type for tables.</summary>
    private const string TableType = "table";

    /// <summary>Automatic unique index with signed rowid locators.</summary>
    private const string SignedIndex = "sqlite_autoindex_ids_1";

    /// <summary>Ordinary index with no primary fields in its declared terms.</summary>
    private const string NoteIndex = "ix_none";

    /// <summary>Leading note in the primary fixture.</summary>
    private const string FirstNote = "tag01";

    /// <summary>Signed rowids restore aliases, preserve duplicate results and use detached prefixes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RowIdLocators()
    {
        const long negative = -8;
        await using var stream = new MemoryStream(SqliteLocatorFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        object?[] prefix = ["signed"];
        var pending = snapshot.SeekNamedIndexAsync(SignedIndex, prefix, CancellationToken.None);
        prefix[0] = "other";
        var row = await pending.SingleAsync();
        await Assert.That(row["ID"]).IsEqualTo(negative);
        await Assert.That(row["payload"]).IsEqualTo("old");
        var missing = await snapshot.SeekNamedIndexAsync(SignedIndex, ["absent"], CancellationToken.None).ToArrayAsync();
        await Assert.That(missing.Length).IsEqualTo(0);
        await Assert.That(() => snapshot.SeekNamedIndexAsync(SignedIndex, [], CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Equal secondary keys return every matching table row in locator order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateEntries()
    {
        const int count = 2;
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = await snapshot.SeekNamedIndexAsync("IX_CATEGORY", ["same"], CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[1]["id"]).IsEqualTo((long)count);
    }

    /// <summary>Inherited, overlapping and appended primary fields resolve the same logical record.</summary>
    /// <param name="name">Provider-created index.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(NoteIndex)]
    [Arguments("ix_partial")]
    [Arguments("sqlite_autoindex_readings_2")]
    public async Task CompositeLocator(string name)
    {
        const long expected = 62;
        await using var stream = new MemoryStream(SqliteLocatorFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var row = await snapshot.SeekNamedIndexAsync(name, [FirstNote], CancellationToken.None).SingleAsync();
        await Assert.That(row["device"]).IsEqualTo("D1");
        await Assert.That(row["doubled"]).IsEqualTo(expected);
        await Assert.That(string.Join(",", row.Keys)).IsEqualTo("note,device,tick,doubled");
    }

    /// <summary>Repeated, reordered primary components need no suffix and retain secondary order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullyCoveredPrimary()
    {
        const long last = 31;
        const int expected = 2;
        await using var stream = new MemoryStream(SqliteLocatorFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        object?[] upper = [last];
        var range = snapshot.ReadNamedIndexRangeAsync("ix_all", [], upper, operation.Token);
        upper[0] = 0L;
        var rows = await range.ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[0]["note"]).IsEqualTo("tag02");
        await Assert.That(rows[1]["note"]).IsEqualTo(FirstNote);
        await using var cursor = range.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Malformed logical locators cannot be used as table keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidLocatorShape()
    {
        const uint root = 2;
        const string idTable = "ids";
        const string sample = "one";
        var signed = SqliteAutoIndex.Lookup(
            new(IndexType, SignedIndex, idTable, root, null),
            new(TableType, idTable, idTable, root, "CREATE TABLE ids(label TEXT UNIQUE)"));
        await Assert.That(() => signed.Locate([sample])).Throws<InvalidDataException>();
        await Assert.That(() => signed.Locate([sample, "1"])).Throws<InvalidDataException>();
        var primary = SqliteAutoIndex.Lookup(
            new(IndexType, NoteIndex, "t", root, "CREATE INDEX ix_none ON t(note)"),
            new(TableType, "t", "t", root, "CREATE TABLE t(k TEXT PRIMARY KEY,note TEXT) WITHOUT ROWID"));
        await Assert.That(() => primary.Locate([sample, null])).Throws<InvalidDataException>();
    }

    /// <summary>Computed primary values still require the original field in the locator suffix.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpressionKeepsOriginalPrimaryKey()
    {
        const uint root = 2;
        const string owner = "readings_by_device";
        const string index = "ix_folded";
        const string device = "D1";
        var lookup = SqliteAutoIndex.Lookup(
            new(IndexType, index, owner, root, "CREATE INDEX ix_folded ON readings_by_device(lower(device),tick DESC)"),
            new(TableType, owner, owner, root, "CREATE TABLE readings_by_device(device TEXT,tick INTEGER,PRIMARY KEY(device,tick)) WITHOUT ROWID"));
        await Assert.That(lookup.Locate(["d1", 1L, device])).IsEqualTo(0L);
        await Assert.That(lookup.Key[0]).IsEqualTo(device);
        await Assert.That(lookup.Key[1]).IsEqualTo(1L);
        await Assert.That(() => lookup.Locate(["d1", 1L])).Throws<InvalidDataException>();
    }

    /// <summary>Reject missing, mismatched and past-end targets before emitting a row.</summary>
    /// <param name="page">Secondary leaf page.</param>
    /// <param name="index">Secondary catalog entry.</param>
    /// <param name="label">Stored key prefix.</param>
    /// <param name="offset">Number of bytes following the prefix before the locator component.</param>
    /// <param name="replacement">Replacement locator component.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(10, SignedIndex, "abcde", 0, 34)]
    [Arguments(10, SignedIndex, "abcde", 0, 44)]
    [Arguments(4, NoteIndex, FirstNote, 2, 32)]
    [Arguments(4, NoteIndex, "tag03", 2, 1)]
    public async Task DanglingLocator(int page, string index, string label, int offset, int replacement)
    {
        const int pageSize = 512;
        var bytes = SqliteLocatorFixture.Data();
        var start = (page - 1) * pageSize;
        var encoded = Encoding.UTF8.GetBytes(label);
        var position = bytes.AsSpan(start, pageSize).IndexOf(encoded);
        await Assert.That(position).IsGreaterThan(0);
        bytes[start + position + encoded.Length + offset] = checked((byte)replacement);
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await snapshot.SeekNamedIndexAsync(index, [label], CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }
}
