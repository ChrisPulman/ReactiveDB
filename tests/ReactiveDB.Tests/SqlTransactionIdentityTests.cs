// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies unsigned transaction identity lifetimes.</summary>
public sealed class SqlTransactionIdentityTests
{
    /// <summary>Identity projection.</summary>
    private const string IdentityQuery = "SELECT txid_current() AS id";

    /// <summary>Repeated expressions and subqueries share a statement identity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Statements()
    {
        var db = new Database();
        var query = db.Current.QuerySql("SELECT txid_current() AS a, (SELECT txid_current()) AS b", CancellationToken.None);
        var row = await query.SingleAsync();
        await Assert.That(row["a"] is ulong).IsTrue();
        await Assert.That(row["b"]).IsEqualTo(row["a"]);
        await Assert.That((await query.SingleAsync())["a"]).IsEqualTo(row["a"]);
        var next = await db.Current.QuerySql("SELECT txid_current() AS a", CancellationToken.None).SingleAsync();
        await Assert.That(next["a"]).IsNotEqualTo(row["a"]);
    }

    /// <summary>Reads, writes, views and returning expressions share the explicit transaction.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Writes()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static async (tx, token) =>
        {
            var first = await tx.QuerySql(IdentityQuery, token).SingleAsync(token);
            _ = await tx.ExecuteSqlAsync("CREATE TABLE identities (id UBIGINT)", token);
            var output = await tx.ExecuteReturningAsync("INSERT INTO identities VALUES (txid_current()) RETURNING id, txid_current() AS current_id", token);
            await Assert.That(output[0]["id"]).IsEqualTo(first["id"]);
            await Assert.That(output[0]["current_id"]).IsEqualTo(first["id"]);
            _ = await tx.ExecuteSqlAsync("CREATE VIEW identity_view AS SELECT txid_current() AS id", token);
            var view = await tx.QuerySql("SELECT id FROM identity_view", token).SingleAsync(token);
            await Assert.That(view["id"]).IsEqualTo(first["id"]);
        },
            CancellationToken.None);
    }

    /// <summary>Concurrent statement binding never reuses an identity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConcurrentStatements()
    {
        const int count = 32;
        var db = new Database();
        var tasks = new Task<ulong>[count];
        for (var index = 0; index < count; index++)
        {
            tasks[index] = Task.Run(async () =>
            {
                var row = await db.Current.QuerySql(IdentityQuery, CancellationToken.None).SingleAsync();
                return (ulong)row["id"]!;
            });
        }

        var identities = await Task.WhenAll(tasks);
        await Assert.That(new HashSet<ulong>(identities).Count).IsEqualTo(count);
    }

    /// <summary>Concurrent write transactions receive distinct stable identities.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConcurrentTransactions()
    {
        const int count = 16;
        var tasks = new Task<ulong>[count];
        for (var index = 0; index < count; index++)
        {
            tasks[index] = Task.Run(async () =>
            {
                ulong identity = 0;
                _ = await new Database().WriteAsync(
                    async (tx, token) =>
                    {
                        var first = await tx.QuerySql(IdentityQuery, token).SingleAsync(token);
                        identity = (ulong)first["id"]!;
                        var second = await tx.QuerySql(IdentityQuery, token).SingleAsync(token);
                        await Assert.That(second["id"]).IsEqualTo(first["id"]);
                    },
                    CancellationToken.None);
                return identity;
            });
        }

        var identities = await Task.WhenAll(tasks);
        await Assert.That(new HashSet<ulong>(identities).Count).IsEqualTo(count);
    }

    /// <summary>A rolled-back transaction consumes its identity permanently.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Rollback()
    {
        var db = new Database();
        object? previous = null;
        await Assert.That(async () => await db.WriteAsync(
            async (tx, token) =>
        {
            previous = (await tx.QuerySql(IdentityQuery, token).SingleAsync(token))["id"];
            throw new InvalidOperationException();
        },
            CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await db.WriteAsync(
            async (tx, token) =>
        {
            var next = await tx.QuerySql(IdentityQuery, token).SingleAsync(token);
            await Assert.That(next["id"]).IsNotEqualTo(previous);
        },
            CancellationToken.None);
    }
}
