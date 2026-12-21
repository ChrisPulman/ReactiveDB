// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises named snapshot reads and SQL over immutable SQLite images.</summary>
public sealed class SqliteSnapshotQueryTests
{
    /// <summary>Source table name.</summary>
    private const string FixtureName = "events";

    /// <summary>Fixture table.</summary>
    private const string TableName = "readings";

    /// <summary>Committed row count.</summary>
    private const int RowCount = 2;

    /// <summary>Second identifier.</summary>
    private const long SecondId = 2L;

    /// <summary>Named reads restore integer primary keys from row identifiers.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task WalNamedReadsRestoreAliases()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        var info = await snapshot.DescribeTableAsync(TableName, CancellationToken.None);
        await Assert.That(info.Name).IsEqualTo(TableName);
        await Assert.That(info.WithoutRowId).IsFalse();
        await Assert.That(info.Strict).IsFalse();
        var rows = await Collect(snapshot.ReadNamedRowsAsync(TableName, CancellationToken.None));
        await Assert.That(rows.Count).IsEqualTo(RowCount);
        await Assert.That(rows[0]["id"]).IsEqualTo((object)1L);
        await Assert.That(rows[0]["value"]).IsEqualTo((object)"after");
        await Assert.That(rows[1]["id"]).IsEqualTo((object)SecondId);
    }

    /// <summary>SQL observes WAL commits through filters, sorting, aggregates and nulls.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task WalSqlFiltersSortsAndAggregates()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, false, CancellationToken.None);
        var rows = await Collect(snapshot.QuerySqliteAsync("SELECT id, value FROM sqlite_scan('input','readings') WHERE id > 1 ORDER BY id DESC", CancellationToken.None));
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo((object)SecondId);
        rows = await Collect(snapshot.QuerySqliteAsync("SELECT COUNT(*) AS total, NULL AS absent FROM sqlite_scan('input','readings')", CancellationToken.None));
        await Assert.That(rows[0]["total"]).IsEqualTo((object)(long)RowCount);
        await Assert.That(rows[0]["absent"]).IsNull();
    }

    /// <summary>WITHOUT ROWID records return declaration order rather than key storage order.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task WithoutRowIdReadsDeclarationOrder()
    {
        await using var database = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        var info = await snapshot.DescribeTableAsync(FixtureName, CancellationToken.None);
        await Assert.That(info.WithoutRowId).IsTrue();
        var rows = await Collect(snapshot.ReadNamedRowsAsync(FixtureName, CancellationToken.None));
        await Assert.That(string.Join(",", rows[0].Keys)).IsEqualTo("value,sensor,tick");
        await Assert.That(rows[0]["value"]).IsEqualTo((object)"v2");
        await Assert.That(rows[0]["sensor"]).IsEqualTo((object)1L);
        await Assert.That(rows[0]["tick"]).IsEqualTo((object)SecondId);
    }

    /// <summary>Missing names and cancellation are reported by the instance entry points.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidRequestsAndCancellationFail()
    {
        await using var database = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        await Assert.That(async () => await snapshot.DescribeTableAsync("missing", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Collect(snapshot.ReadNamedRowsAsync("missing", CancellationToken.None))).Throws<ArgumentException>();
        await Assert.That(async () => await snapshot.DescribeTableAsync(FixtureName, new(true))).Throws<OperationCanceledException>();
        await Assert.That(async () => await Collect(snapshot.ReadNamedRowsAsync(FixtureName, new(true)))).Throws<OperationCanceledException>();
        await Assert.That(async () => await Collect(snapshot.QuerySqliteAsync("SELECT * FROM sqlite_scan('input','events')", new(true)))).Throws<OperationCanceledException>();
    }

    /// <summary>Disposing a partial result leaves the same snapshot available for the next query.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task PartialReadsReleaseCursors()
    {
        await using var database = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        const uint tableRoot = 2;
        await using (var cursor = snapshot.ReadIndexPagesAsync(tableRoot, operation.Token).GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await using (var cursor = snapshot.ReadNamedRowsAsync(FixtureName, operation.Token).GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await using (var cursor = snapshot.QuerySqliteAsync("SELECT sensor FROM sqlite_scan('input','events')", operation.Token).GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await enumeration.CancelAsync();
        await Assert.That((await snapshot.DescribeTableAsync(FixtureName, CancellationToken.None)).WithoutRowId).IsTrue();
    }

    /// <summary>Both projections propagate invalid table pages after successful metadata resolution.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidStorageFailsBothReaders()
    {
        const int secondPage = 512;
        var bytes = SqliteIndexFixtures.Small();
        bytes[secondPage] = byte.MaxValue;
        await using var database = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(database, false, CancellationToken.None);
        var named = snapshot.ReadNamedRowsAsync(FixtureName, CancellationToken.None);
        var query = snapshot.QuerySqliteAsync("SELECT * FROM sqlite_scan('input','events')", CancellationToken.None);
        await Assert.That(async () => await Collect(named)).Throws<InvalidDataException>();
        await Assert.That(async () => await Collect(query)).Throws<InvalidDataException>();
    }

    /// <summary>Materializes rows while retaining dictionary order.</summary>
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
