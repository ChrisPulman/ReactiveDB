// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct row access through committed SQLite WAL overlays.</summary>
public sealed class SqliteAccessWalTests
{
    /// <summary>Source table.</summary>
    private const string TableName = "readings";

    /// <summary>Value in the new WAL record.</summary>
    private const string InsertedText = "second";

    /// <summary>The updated row identifier.</summary>
    private const long UpdatedRow = 1;

    /// <summary>The inserted row identifier.</summary>
    private const long InsertedRow = 2;

    /// <summary>Point reads observe committed updates and inserts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PointReadsUseCommittedWalOverlay()
    {
        await using var data = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(data, wal, true, CancellationToken.None);
        var updated = await snapshot.ReadRowAsync(TableName, UpdatedRow, CancellationToken.None);
        var inserted = await snapshot.ReadRowAsync(TableName, InsertedRow, CancellationToken.None);
        var missing = await snapshot.ReadRowAsync(TableName, InsertedRow + 1, CancellationToken.None);
        await Assert.That(updated).IsNotNull();
        await Assert.That(updated!.RowId).IsEqualTo(UpdatedRow);
        await Assert.That(updated.Values[1]).IsEqualTo("after");
        await Assert.That(inserted).IsNotNull();
        await Assert.That(inserted!.RowId).IsEqualTo(InsertedRow);
        await Assert.That(inserted.Values[1]).IsEqualTo(InsertedText);
        await Assert.That(missing).IsNull();
    }

    /// <summary>Inclusive ranges observe both committed values and their boundary rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InclusiveRangesUseCommittedWalOverlay()
    {
        await using var data = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(data, wal, true, CancellationToken.None);
        var rows = await snapshot.ReadRowRangeAsync(TableName, UpdatedRow, InsertedRow, CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0].RowId).IsEqualTo(UpdatedRow);
        await Assert.That(rows[0].Values[1]).IsEqualTo("after");
        await Assert.That(rows[1].RowId).IsEqualTo(InsertedRow);
        await Assert.That(rows[1].Values[1]).IsEqualTo(InsertedText);
        var singleton = await snapshot.ReadRowRangeAsync(TableName, InsertedRow, InsertedRow, CancellationToken.None).ToArrayAsync();
        await Assert.That(singleton.Length).IsEqualTo(1);
        await Assert.That(singleton[0].RowId).IsEqualTo(InsertedRow);
        await Assert.That(singleton[0].Values[1]).IsEqualTo(InsertedText);
    }
}
