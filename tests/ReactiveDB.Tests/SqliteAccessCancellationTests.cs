// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and reuse of SQLite row access operations.</summary>
public sealed class SqliteAccessCancellationTests
{
    /// <summary>The fixture table name.</summary>
    private const string TableName = "readings";

    /// <summary>The first committed row identifier.</summary>
    private const long FirstRowId = 1L;

    /// <summary>The second committed row identifier.</summary>
    private const long SecondRowId = 2L;

    /// <summary>The number of committed rows in the requested range.</summary>
    private const int ExpectedCount = 2;

    /// <summary>Already cancelled operation tokens stop point and range reads.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PreCancelledReadsThrow()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(async () => await snapshot.ReadRowAsync(TableName, FirstRowId, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await Collect(snapshot.ReadRowRangeAsync(TableName, FirstRowId, SecondRowId, cancellation.Token))).Throws<OperationCanceledException>();
    }

    /// <summary>Cancelling the enumerator after its first row stops streaming and permits replay.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EnumeratorCancellationAllowsReplay()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        var range = snapshot.ReadRowRangeAsync(TableName, FirstRowId, SecondRowId, CancellationToken.None);
        await using (var cursor = range.GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.RowId).IsEqualTo(FirstRowId);
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var rows = await Collect(range);
        await Assert.That(rows.Count).IsEqualTo(ExpectedCount);
        await Assert.That(rows[0].RowId).IsEqualTo(FirstRowId);
        await Assert.That(rows[0].Values[1]).IsEqualTo("after");
        await Assert.That(rows[1].RowId).IsEqualTo(SecondRowId);
        await Assert.That(rows[1].Values[1]).IsEqualTo("second");
        var point = await snapshot.ReadRowAsync(TableName, SecondRowId, CancellationToken.None);
        await Assert.That(point).IsNotNull();
        await Assert.That(point!.RowId).IsEqualTo(SecondRowId);
    }

    /// <summary>Collects a range for replay assertions.</summary>
    /// <param name="source">The source range.</param>
    /// <returns>The rows in enumeration order.</returns>
    private static async Task<List<SqliteRow>> Collect(IAsyncEnumerable<SqliteRow> source)
    {
        var rows = new List<SqliteRow>();
        await foreach (var row in source)
        {
            rows.Add(row);
        }

        return rows;
    }
}
