// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies constant-list index candidates against sequential evaluation.</summary>
public sealed class SqlIndexStreamingTests
{
    /// <summary>Unknown list columns retain ordinary binding errors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnknownColumn()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
        await Assert.That(async () => await db.Current.QuerySql("SELECT id FROM items WHERE missing IN (1)", CancellationToken.None).ToArrayAsync()).Throws<Exception>();
    }

    /// <summary>Incompatible constants preserve comparison errors after indexing.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IncompatibleConstants()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, code INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,10)", token);
        const string query = "SELECT id FROM items WHERE code IN ('bad')";
        await Assert.That(async () => await db.Current.QuerySql(query, token).ToArrayAsync()).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("CREATE INDEX streaming_codes ON items(code)", token);
        await Assert.That(async () => await db.Current.QuerySql(query, token).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Compares ordered results with and without secondary indexes.</summary>
    /// <param name="predicate">Predicate under test.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("id IN (3,1,1,NULL,99)")]
    [Arguments("code IN (20,10,10,NULL,99)")]
    [Arguments("name IN ('c','a','a',NULL,'missing')")]
    [Arguments("code IN (NULL)")]
    [Arguments("code IN (99)")]
    [Arguments("code IN (10,20,10.0,99)")]
    [Arguments("code IN (99,10,10,99)")]
    [Arguments("code IN (99,20,10,20)")]
    [Arguments("code IN (10) AND id > 1")]
    [Arguments("code IN (10) OR id = 3")]
    [Arguments("code IN (10.2)")]
    [Arguments("other IN (1,2)")]
    public async Task MatchesScan(string predicate)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, code INTEGER, name VARCHAR, other INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,10,'a',1),(2,10,'b',2),(3,20,'c',3),(4,NULL,NULL,NULL)", token);
        var query = $"SELECT id FROM items WHERE {predicate} ORDER BY id";
        var expected = await db.Current.QuerySql(query, token).ToArrayAsync();
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX pairs ON items(name, code)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX groups ON items(other, code)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX streaming_codes ON items(code)", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX names ON items(name)", token);
        var actual = await db.Current.QuerySql(query, token).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index]["id"]).IsEqualTo(expected[index]["id"]);
        }
    }

    /// <summary>Stops grouped probes early and checks cancellation between owners.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EarlyStop()
    {
        var db = new Database();
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, code INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,10),(2,10),(3,20)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX early_codes ON items(code)", token);
        const string query = "SELECT id FROM items WHERE code IN (10,20)";
        await Assert.That(await db.Current.QuerySql($"{query} LIMIT 1", token).CountAsync()).IsEqualTo(1);
        await using var reader = db.Current.QuerySql(query, token).GetAsyncEnumerator(token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
    }
}
