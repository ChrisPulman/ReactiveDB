// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads a genuine SQLite WAL at transaction boundaries.</summary>
public sealed class SqliteWalSnapshotTests
{
    /// <summary>The value after the first committed transaction.</summary>
    private const string UpdatedValue = "after";

    /// <summary>The fixture table name.</summary>
    private const string TableName = "readings";

    /// <summary>The fixture page size.</summary>
    private const int FixturePageSize = 512;

    /// <summary>The number of columns in each record.</summary>
    private const int ColumnCount = 2;

    /// <summary>The number of rows after both transactions.</summary>
    private const int CommittedRowCount = 2;

    /// <summary>The identifier of the second row.</summary>
    private const long SecondRowId = 2L;

    /// <summary>An empty WAL exposes the database image.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task EmptyWalReadsBaseDatabase()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream();
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        await VerifySchema(snapshot);
        await VerifyRows(snapshot, "before", false);
    }

    /// <summary>A truncated final frame leaves the preceding transaction visible.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task TruncatedFinalFrameReadsLastCommit()
    {
        var bytes = SqliteWalFixture.Wal();
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(bytes, 0, bytes.Length - 1);
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        await VerifySchema(snapshot);
        await VerifyRows(snapshot, UpdatedValue, false);
    }

    /// <summary>A complete WAL exposes both committed transactions.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task CompleteWalReadsLatestCommit()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        await VerifySchema(snapshot);
        await VerifyRows(snapshot, UpdatedValue, true);
    }

    /// <summary>Concurrent catalog and table enumerations share a stable snapshot.</summary>
    /// <returns>A task representing the assertions.</returns>
    [Test]
    public async Task ConcurrentReadsObserveSameCommit()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        await Task.WhenAll(VerifySchema(snapshot), VerifyRows(snapshot, UpdatedValue, true), VerifyRows(snapshot, UpdatedValue, true));
    }

    /// <summary>Checks the public catalog view.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <returns>A task representing the assertions.</returns>
    private static async Task VerifySchema(SqliteSnapshot snapshot)
    {
        var entries = new List<SqliteSchemaEntry>();
        await foreach (var entry in snapshot.ReadSchemaAsync(CancellationToken.None))
        {
            entries.Add(entry);
        }

        await Assert.That(snapshot.PageSize).IsEqualTo(FixturePageSize);
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Type).IsEqualTo("table");
        await Assert.That(entries[0].Name).IsEqualTo(TableName);
        await Assert.That(entries[0].TableName).IsEqualTo(TableName);
    }

    /// <summary>Checks the physical row values at the selected commit.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <param name="firstValue">Expected value of the first row.</param>
    /// <param name="hasSecond">Whether the second transaction is visible.</param>
    /// <returns>A task representing the assertions.</returns>
    private static async Task VerifyRows(SqliteSnapshot snapshot, string firstValue, bool hasSecond)
    {
        var rows = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadTableAsync(TableName, CancellationToken.None))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(hasSecond ? CommittedRowCount : 1);
        await Assert.That(rows[0].RowId).IsEqualTo(1L);
        await Assert.That(rows[0].Values.Count).IsEqualTo(ColumnCount);
        await Assert.That(rows[0].Values[0]).IsNull();
        await Assert.That(rows[0].Values[1]).IsEqualTo(firstValue);
        if (!hasSecond)
        {
            return;
        }

        await Assert.That(rows[1].RowId).IsEqualTo(SecondRowId);
        await Assert.That(rows[1].Values.Count).IsEqualTo(ColumnCount);
        await Assert.That(rows[1].Values[0]).IsNull();
        await Assert.That(rows[1].Values[1]).IsEqualTo("second");
    }
}
