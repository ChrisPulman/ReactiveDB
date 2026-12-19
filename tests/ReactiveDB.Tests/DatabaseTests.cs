// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises multi-table publication, isolation and rollback.</summary>
public sealed class DatabaseTests
{
    /// <summary>Source table.</summary>
    private static readonly TableDefinition<int, int> Source = new TableDefinition<int, int>("source", static id => id).WithColumn("id", static id => id);

    /// <summary>Destination table.</summary>
    private static readonly TableDefinition<int, string> Target = new("target", static text => text.Length);

    /// <summary>Checks that snapshots never observe half a transfer.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task AtomicTransfer()
    {
        var database = await CreateAsync();
        var original = database.Current;
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var changes = database.WatchAsync(producer.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await changes.MoveNextAsync()).IsTrue();
        var pending = changes.MoveNextAsync();
        Table<int, string>? escaped = null;
        var version = await database.WriteAsync(
            async (transaction, token) =>
        {
            var source = transaction.Open(Source);
            _ = await source.DeleteAsync(static _ => true, token);
            escaped = transaction.Open(Target);
            _ = await escaped.InsertAsync(["a"], token);
            await Assert.That(transaction.Open(Target).Current.Rows[1]).IsEqualTo("a");
            await Assert.That(database.Current.Version).IsEqualTo(1L);
        },
            producer.Token);
        await Assert.That(await pending).IsTrue();
        await Assert.That(changes.Current.Version).IsEqualTo(version);
        _ = await escaped!.DeleteAsync(static _ => true, producer.Token);
        var alias = new TableDefinition<int, int>("SOURCE", static id => id);
        await Assert.That(original.Open(alias).Current.Rows[1]).IsEqualTo(1);
        await Assert.That(database.Current.Open(Source).Current.Rows.IsEmpty).IsTrue();
        await Assert.That(database.Current.Open(Target).Current.Rows[1]).IsEqualTo("a");
        await Assert.That(original.Open(Target).Current.Rows.IsEmpty).IsTrue();
    }

    /// <summary>Checks failed writes and cancellation after staging.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Rollback()
    {
        var database = await CreateAsync();
        await Assert.That(async () => await database.WriteAsync(
            static async (transaction, token) =>
        {
            transaction.Drop(Target.Name);
            _ = await transaction.Open(Source).InsertAsync([1], token);
        },
            CancellationToken.None)).Throws<InvalidOperationException>();
        using var cancel = new CancellationTokenSource();
        await Assert.That(async () => await database.WriteAsync(
            async (transaction, _) =>
        {
            transaction.Drop(Source.Name);
            await cancel.CancelAsync();
        },
            cancel.Token)).Throws<OperationCanceledException>();
        await Assert.That(database.Current.Version).IsEqualTo(1L);
        await Assert.That(database.Current.Names).Contains(Target.Name);
    }

    /// <summary>Checks conflict detection without replaying callbacks.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentCommit()
    {
        var database = new Database();
        await Assert.That(async () => await database.WriteAsync(
            async (outer, token) =>
        {
            _ = outer.Create(Target);
            _ = await database.WriteAsync(
                static (inner, innerToken) =>
            {
                _ = inner.Create(Source);
                return ValueTask.CompletedTask;
            },
                token);
        },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Names).Contains(Source.Name);
        await Assert.That(database.Current.Names).DoesNotContain(Target.Name);
    }

    /// <summary>Validates names, creation, drop and replacement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CatalogChanges()
    {
        var database = await CreateAsync();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
        {
            var nullName = await Assert.That(() => transaction.Drop(null!)).Throws<ArgumentNullException>();
            await Assert.That(nullName!.ParamName).IsEqualTo("name");
            await Assert.That(() => transaction.Create(Source)).Throws<InvalidOperationException>();
            transaction.Drop(Source.Name);
            await Assert.That(() => transaction.Drop(Source.Name)).Throws<KeyNotFoundException>();
            var replacement = transaction.Create(Source);
            await Assert.That(() => transaction.Create(Source)).Throws<InvalidOperationException>();
            _ = await replacement.InsertAsync([0], token);
            _ = transaction.Open(Target);
            transaction.Drop(Target.Name);
        },
            CancellationToken.None);
        await Assert.That(database.Current.Open(Source).Current.Rows[0]).IsEqualTo(0);
        await Assert.That(() => database.Current.Open(Target)).Throws<KeyNotFoundException>();
    }

    /// <summary>Checks binding to staged and committed table schemas.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CatalogQueries()
    {
        const string sql = "SELECT COUNT(*) AS n FROM SOURCE";
        var database = await CreateAsync();
        var snapshot = database.Current;
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                var before = transaction.QuerySql(sql, token);
                _ = await transaction.Open(Source).InsertAsync([0], token);
                var after = transaction.QuerySql(sql, token);
                await Assert.That((await before.SingleAsync(token))["n"]).IsEqualTo(1L);
                await Assert.That((await after.SingleAsync(token))["n"]).IsEqualTo((long)transaction.Open(Source).Current.Rows.Count);
            },
            CancellationToken.None);
        await Assert.That((await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync())["n"]).IsEqualTo(1L);
        await Assert.That(() => snapshot.QuerySql("SELECT * FROM target", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(() => snapshot.QuerySql("SELECT * FROM missing", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Creates a consistent starting catalog.</summary>
    /// <returns>A database at version one.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
        {
            _ = await transaction.Create(Source).InsertAsync([1], token);
            _ = transaction.Create(Target);
        },
            CancellationToken.None);
        return database;
    }
}
