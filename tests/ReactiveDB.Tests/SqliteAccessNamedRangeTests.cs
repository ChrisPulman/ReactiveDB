// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named rowid range reads from SQLite snapshots.</summary>
public sealed class SqliteAccessNamedRangeTests
{
    /// <summary>Rowid table in the WAL fixture.</summary>
    private const string TableName = "readings";

    /// <summary>Table in the WITHOUT ROWID fixture.</summary>
    private const string WithoutRowIdTable = "events";

    /// <summary>Second rowid in the WAL fixture.</summary>
    private const long SecondRowId = 2;

    /// <summary>The range includes both endpoints and agrees with the named full scan.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RangeIncludesBothBoundsAndMatchesNamedScan()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        var all = await Collect(snapshot.ReadNamedRowsAsync(TableName, CancellationToken.None));
        var range = await Collect(snapshot.ReadNamedRowRangeAsync(TableName, 1, SecondRowId, CancellationToken.None));

        const string valueColumn = "value";
        const int rowCount = 2;
        await Assert.That(all.Count).IsEqualTo(rowCount);
        await Assert.That(range.Count).IsEqualTo(all.Count);
        await Assert.That(range[0]["id"]).IsEqualTo((object)1L);
        await Assert.That(range[1]["id"]).IsEqualTo((object)SecondRowId);
        await Assert.That(range[0][valueColumn]).IsEqualTo(all[0][valueColumn]);
        await Assert.That(range[1][valueColumn]).IsEqualTo(all[1][valueColumn]);

        var single = await Collect(snapshot.ReadNamedRowRangeAsync(TableName, SecondRowId, SecondRowId, CancellationToken.None));
        await Assert.That(single.Count).IsEqualTo(1);
        await Assert.That(single[0]["id"]).IsEqualTo(all[1]["id"]);
        await Assert.That(single[0][valueColumn]).IsEqualTo(all[1][valueColumn]);
    }

    /// <summary>Named rowid ranges cannot address WITHOUT ROWID tables.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task WithoutRowIdTableIsRejected()
    {
        await using var database = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadNamedRowRangeAsync(WithoutRowIdTable, 1, SecondRowId, CancellationToken.None))).Throws<NotSupportedException>();
    }

    /// <summary>Reversed bounds are rejected when the range is requested.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReversedBoundsAreRejectedImmediately()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        await Assert.That(() => snapshot.ReadNamedRowRangeAsync(TableName, SecondRowId, 1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Materializes named rows for comparison.</summary>
    /// <param name="source">Rows to collect.</param>
    /// <returns>The collected rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> Collect(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> source)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in source)
        {
            rows.Add(row);
        }

        return rows;
    }
}
