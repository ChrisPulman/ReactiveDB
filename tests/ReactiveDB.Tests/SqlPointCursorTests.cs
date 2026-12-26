// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks deferred point-query enumeration and independent cursor lifetimes.</summary>
public sealed class SqlPointCursorTests
{
    /// <summary>Direct query selecting the existing primary key.</summary>
    private const string Query = "SELECT id, label FROM points WHERE id = 1";

    /// <summary>Expected primary key.</summary>
    private const int ExistingKey = 1;

    /// <summary>Checks that each cursor independently visits the captured row exactly once.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IndependentCursorsCanRepeatBoundQuery()
    {
        var database = await CreateAsync();
        var query = SqlPointProjection.Bind(database.Current, Query, CancellationToken.None)!;
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();

        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current["id"]).IsEqualTo(ExistingKey);
        await Assert.That(second.Current["label"]).IsEqualTo("one");
        await Assert.That(await first.MoveNextAsync()).IsFalse();
        await Assert.That(await second.MoveNextAsync()).IsFalse();
        await Assert.That((await query.SingleAsync())["id"]).IsEqualTo(ExistingKey);
    }

    /// <summary>Observes either cancellation source after binding and before the first lookup.</summary>
    /// <param name="statementCancellation">Whether to cancel the statement instead of its consumer.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancellationBeforeFirstRowIsDeferred(bool statementCancellation)
    {
        var database = await CreateAsync();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = SqlPointProjection.Bind(database.Current, Query, statement.Token)!;
        await using var cursor = query.GetAsyncEnumerator(consumer.Token);
        await (statementCancellation ? statement : consumer).CancelAsync();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation of one enumeration cannot leak into a sibling or subsequent read.</summary>
    /// <param name="cancelFirst">Cancel the original cursor or the additional one.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IsolateConsumerCancellationAsync(bool cancelFirst)
    {
        var database = await CreateAsync();
        var query = database.Current.QuerySql(Query, CancellationToken.None);
        using var source = new CancellationTokenSource();
        await using var first = query.GetAsyncEnumerator(cancelFirst ? source.Token : default);
        await using var second = query.GetAsyncEnumerator(cancelFirst ? default : source.Token);
        await source.CancelAsync();
        var canceled = cancelFirst ? first : second;
        var live = cancelFirst ? second : first;
        var error = await Assert.That(async () => await canceled.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(SqlDiagnostic.Get(error!)!.Category).IsEqualTo(SqlDiagnosticCategory.Cancellation);
        await Assert.That(SqlDiagnostic.Get(error!)!.Length).IsEqualTo(Query.Length);
        await Assert.That(await live.MoveNextAsync()).IsTrue();
        await Assert.That(live.Current["id"]).IsEqualTo(ExistingKey);
        await Assert.That(await live.MoveNextAsync()).IsFalse();
        await Assert.That((await query.SingleAsync())["id"]).IsEqualTo(ExistingKey);
    }

    /// <summary>Returns an empty sequence for a valid integral key absent from the captured table.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MissingRowCompletesEveryCursor()
    {
        const string missing = "SELECT id FROM points WHERE id = 2";
        var database = await CreateAsync();
        var query = SqlPointProjection.Bind(database.Current, missing, CancellationToken.None)!;
        await using var cursor = query.GetAsyncEnumerator();

        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        await Assert.That(await query.CountAsync()).IsEqualTo(0);
    }

    /// <summary>Disposal before and after a read leaves other cursors usable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DisposingOneCursorDoesNotDisposeTheQuery()
    {
        var database = await CreateAsync();
        var query = SqlPointProjection.Bind(database.Current, Query, CancellationToken.None)!;
        var unread = query.GetAsyncEnumerator();
        await unread.DisposeAsync();
        await unread.DisposeAsync();
        await Assert.That(await unread.MoveNextAsync()).IsFalse();
        var read = query.GetAsyncEnumerator();
        await Assert.That(await read.MoveNextAsync()).IsTrue();
        await read.DisposeAsync();
        await Assert.That(await read.MoveNextAsync()).IsFalse();
        await Assert.That((await query.SingleAsync())["id"]).IsEqualTo(ExistingKey);
    }

    /// <summary>Cached point syntax still respects plan capture and changes to the name scope.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CachedQueriesRespectResolution()
    {
        var database = await CreateAsync();
        var snapshot = database.Current;
        await Assert.That((await snapshot.QuerySql(Query, default).SingleAsync())["label"]).IsEqualTo("one");
        await Assert.That(SqlPointProjection.Reuse(snapshot, Query, default) is not null).IsTrue();
        var reused = SqlPointProjection.Reuse(snapshot, Query, default);
        await Assert.That(reused is not null).IsTrue();
        _ = SqlExplain.Bind(
            "EXPLAIN SELECT * FROM points",
            name =>
            {
                reused = SqlPointProjection.Reuse(snapshot, Query, default);
                return snapshot.ResolveSource(name);
            },
            0,
            null,
            default,
            default);
        await Assert.That(reused is null).IsTrue();
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA extra", default);
        await Assert.That(SqlPointProjection.Reuse(database.Current, Query, default) is null).IsTrue();
        await Assert.That(await database.Current.QuerySql(Query, default).CountAsync()).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("SET search_path = 'extra,main'", default);
        await Assert.That(SqlPointProjection.Reuse(snapshot, Query, default) is null).IsTrue();
    }

    /// <summary>Creates the SQL primary-key fixture.</summary>
    /// <returns>A database containing one point-query candidate.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE points (id INTEGER PRIMARY KEY, label VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO points VALUES (1, 'one')", CancellationToken.None);
        return database;
    }
}
