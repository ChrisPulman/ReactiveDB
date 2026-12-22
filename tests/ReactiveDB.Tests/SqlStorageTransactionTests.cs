// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies storage metadata follows transaction and snapshot visibility.</summary>
public sealed class SqlStorageTransactionTests
{
    /// <summary>Create Table.</summary>
    private const string CreateTable = "CREATE TABLE t (i INTEGER)";

    /// <summary>Insert First.</summary>
    private const string InsertFirst = "INSERT INTO t VALUES (1)";

    /// <summary>Count Field.</summary>
    private const string CountField = "count";

    /// <summary>Committed Count.</summary>
    private const long CommittedCount = 3L;

    /// <summary>Staged Count.</summary>
    private const long StagedCount = 2L;

    /// <summary>Storage metadata query for the fixture table.</summary>
    private const string Query = "PRAGMA storage_info('t')";

    /// <summary>Staged writes appear in the transaction while the captured snapshot remains unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StagedWritesAndSnapshots()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateTable, token);
        _ = await db.ExecuteSqlAsync(InsertFirst, token);
        var before = db.Current;

        _ = await db.WriteAsync(
            async (tx, ct) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO t VALUES (2), (3)", ct);
                var staged = await tx.QuerySql(Query, ct).SingleAsync(ct);
                await Assert.That(staged[CountField] is long).IsTrue();
                await Assert.That(staged[CountField]).IsEqualTo(CommittedCount);
                var outside = await db.Current.QuerySql(Query, ct).SingleAsync(ct);
                await Assert.That(outside[CountField]).IsEqualTo(1L);
            },
            token);

        var oldRow = await before.QuerySql(Query, token).SingleAsync(token);
        var newRow = await db.Current.QuerySql(Query, token).SingleAsync(token);
        await Assert.That(oldRow[CountField]).IsEqualTo(1L);
        await Assert.That(newRow[CountField]).IsEqualTo(CommittedCount);
    }

    /// <summary>Rolling back staged changes leaves storage metadata unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RollbackDiscardsStagedCount()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateTable, token);
        _ = await db.ExecuteSqlAsync(InsertFirst, token);
        await Assert.That(async () => await db.WriteAsync(
            static async (tx, ct) =>
            {
                _ = await tx.ExecuteSqlAsync("INSERT INTO t VALUES (2)", ct);
                var staged = await tx.QuerySql(Query, ct).SingleAsync(ct);
                await Assert.That(staged[CountField]).IsEqualTo(StagedCount);
                throw new InvalidOperationException();
            },
            token)).Throws<InvalidOperationException>();

        var row = await db.Current.QuerySql(Query, token).SingleAsync(token);
        await Assert.That(row[CountField]).IsEqualTo(1L);
    }

    /// <summary>A pre-cancelled storage query observes cancellation without changing the transaction.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelledQueryLeavesStagedWritesIntact()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateTable, token);
        _ = await db.WriteAsync(
            async (tx, ct) =>
            {
                _ = await tx.ExecuteSqlAsync(InsertFirst, ct);
                var cancelled = new CancellationToken(true);
                await Assert.That(async () => await tx.QuerySql(Query, cancelled).ToArrayAsync(cancelled)).Throws<OperationCanceledException>();
                var row = await tx.QuerySql(Query, ct).SingleAsync(ct);
                await Assert.That(row[CountField]).IsEqualTo(1L);
            },
            token);
        var committed = await db.Current.QuerySql(Query, token).SingleAsync(token);
        await Assert.That(committed[CountField]).IsEqualTo(1L);
    }
}
