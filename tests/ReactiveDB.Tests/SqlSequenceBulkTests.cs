// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests sequence allocations across bulk operations and durable recovery.</summary>
public sealed class SqlSequenceBulkTests
{
    /// <summary>The sequence's first allocation.</summary>
    private const long First = 10;

    /// <summary>The next allocation.</summary>
    private const long Second = 11;

    /// <summary>The third allocation.</summary>
    private const long Third = 12;

    /// <summary>The allocation following the initial batch.</summary>
    private const long Fourth = 13;

    /// <summary>The next allocation after materializing a copied table.</summary>
    private const long Seventh = 16;

    /// <summary>The number of input rows.</summary>
    private const int Count = 3;

    /// <summary>Identifier output label.</summary>
    private const string Id = "id";

    /// <summary>Input value output label.</summary>
    private const string Input = "n";

    /// <summary>Next identifier query.</summary>
    private const string Next = "SELECT nextval('s') AS id";

    /// <summary>Final series element.</summary>
    private const long LastInput = 2;

    /// <summary>Materializes a generated ID for each inserted and copied row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertAndCreateFromSequenceProjection()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE s START 10", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, n BIGINT)", token);
        var inserted = await db.ExecuteReturningAsync(
            "INSERT INTO items SELECT nextval('s') AS id, i AS n FROM range(3) t(i) RETURNING id, n",
            token);
        await Assert.That(inserted.Count).IsEqualTo(Count);
        await Assert.That(inserted[0][Id]).IsEqualTo(First);
        await Assert.That(inserted[1][Id]).IsEqualTo(Second);
        await Assert.That(inserted[2][Id]).IsEqualTo(Third);
        await Assert.That(inserted[0][Input]).IsEqualTo(0L);
        await Assert.That(inserted[1][Input]).IsEqualTo(1L);

        _ = await db.ExecuteSqlAsync("CREATE TABLE copied AS SELECT nextval('s') AS id, n FROM items ORDER BY n", token);
        var copied = await db.Current.QuerySql("SELECT id, n FROM copied ORDER BY n", token).ToArrayAsync(token);
        await Assert.That(copied.Length).IsEqualTo(Count);
        await Assert.That(copied[0][Id]).IsEqualTo(Fourth);
        await Assert.That(copied[2][Input]).IsEqualTo(LastInput);
        var next = await db.ExecuteReturningAsync(Next, token);
        await Assert.That(next[0][Id]).IsEqualTo(Seventh);
    }

    /// <summary>Leaves the transaction's counter unchanged when a projected stream exhausts it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExhaustionRollsBackCaughtStatement()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE s START 10 MAXVALUE 12", token);
        _ = await db.WriteAsync(
            static async (tx, cancellation) =>
            {
                await Assert.That(async () => await tx.ExecuteReturningAsync(
                    "SELECT nextval('s') AS id FROM range(5)",
                    cancellation)).Throws<InvalidOperationException>();
                var staged = await tx.ExecuteReturningAsync(Next, cancellation);
                await Assert.That(staged[0][Id]).IsEqualTo(First);
            },
            token);
        var next = await db.ExecuteReturningAsync(Next, token);
        await Assert.That(next[0][Id]).IsEqualTo(Second);
    }

    /// <summary>Recovers bulk-generated IDs and the next value after reopening a database file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BulkAllocationSurvivesRecovery()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "bulk.dbrx");
            var token = CancellationToken.None;
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE SEQUENCE s START 10", token);
                _ = await db.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, n BIGINT)", token);
                _ = await db.ExecuteSqlAsync("INSERT INTO items SELECT nextval('s') AS id, i AS n FROM range(3) t(i)", token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            var stored = await reopened.Current.QuerySql("SELECT id FROM items ORDER BY id", token).ToArrayAsync(token);
            await Assert.That(stored.Length).IsEqualTo(Count);
            await Assert.That(stored[0][Id]).IsEqualTo(First);
            await Assert.That(stored[2][Id]).IsEqualTo(Third);
            var next = await reopened.ExecuteReturningAsync(Next, token);
            await Assert.That(next[0][Id]).IsEqualTo(Fourth);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
