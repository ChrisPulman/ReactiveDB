// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of rowid-based snapshot access.</summary>
public sealed class SqliteAccessValidationTests
{
    /// <summary>Table backed by rowids.</summary>
    private const string RowIdTable = "sample";

    /// <summary>Table whose storage has no rowids.</summary>
    private const string WithoutRowIdTable = "no_rowid";

    /// <summary>Upper bound used to reverse the range.</summary>
    private const long ReversedLowerBound = 2;

    /// <summary>Rejects blank names in point and range reads.</summary>
    /// <param name="name">Invalid table name.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    public async Task BlankTableNamesAreRejected(string name)
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadRowAsync(name, 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Consume(snapshot.ReadRowRangeAsync(name, 1, 1, CancellationToken.None))).Throws<ArgumentException>();
    }

    /// <summary>Rejects a null table name in point and range reads.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NullTableNameIsRejected()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadRowAsync(null!, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await Consume(snapshot.ReadRowRangeAsync(null!, 1, 1, CancellationToken.None))).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects names that do not identify a table.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task MissingTableIsRejected()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadRowAsync("missing", 1, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Consume(snapshot.ReadRowRangeAsync("missing", 1, 1, CancellationToken.None))).Throws<ArgumentException>();
    }

    /// <summary>Rowid access cannot address a WITHOUT ROWID table.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task WithoutRowIdTableIsRejected()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        await Assert.That(async () => await snapshot.ReadRowAsync(WithoutRowIdTable, 1, CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(async () => await Consume(snapshot.ReadRowRangeAsync(WithoutRowIdTable, 1, 1, CancellationToken.None))).Throws<NotSupportedException>();
    }

    /// <summary>Reversed bounds fail when the range is requested, before enumeration.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReversedBoundsAreRejectedImmediately()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        await Assert.That(() => snapshot.ReadRowRangeAsync(RowIdTable, ReversedLowerBound, 1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>A disposed snapshot rejects point and range reads.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task DisposedSnapshotRejectsReads()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await snapshot.DisposeAsync();
        await Assert.That(async () => await snapshot.ReadRowAsync(RowIdTable, 1, CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await Consume(snapshot.ReadRowRangeAsync(RowIdTable, 1, 1, CancellationToken.None))).Throws<ObjectDisposedException>();
    }

    /// <summary>Enumerates a range to observe deferred validation.</summary>
    /// <param name="rows">Rows to enumerate.</param>
    /// <returns>The enumeration task.</returns>
    private static async Task Consume(IAsyncEnumerable<SqliteRow> rows)
    {
        await foreach (var row in rows)
        {
            _ = row;
        }
    }
}
