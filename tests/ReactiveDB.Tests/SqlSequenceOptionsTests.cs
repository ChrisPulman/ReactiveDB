// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Bounds, statement rollback and snapshot semantics for sequences.</summary>
public sealed class SqlSequenceOptionsTests
{
    /// <summary>Shared creation statement.</summary>
    private const string Create = "CREATE SEQUENCE s";

    /// <summary>Scalar read.</summary>
    private const string Read = "SELECT currval('s') AS id";

    /// <summary>Scalar increment.</summary>
    private const string Advance = "SELECT nextval('S')";

    /// <summary>Rejects malformed options before catalog publication.</summary>
    /// <param name="options">Malformed clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NO")]
    [Arguments("CYCLE NO CYCLE")]
    [Arguments("NO START 1")]
    [Arguments("INCREMENT BY")]
    [Arguments("START invalid")]
    [Arguments("INCREMENT 0")]
    [Arguments("MINVALUE 4 MAXVALUE 4")]
    [Arguments("START 0")]
    [Arguments("START 4 MAXVALUE 3")]
    public async Task InvalidOptions(string options)
    {
        var db = new Database();
        await Assert.That(async () => await db.ExecuteSqlAsync($"{Create} {options}", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(db.Current.SequenceNames).IsEmpty();
    }

    /// <summary>Wraps in either direction without signed overflow.</summary>
    /// <param name="options">Counter definition.</param>
    /// <param name="first">First value.</param>
    /// <param name="second">Wrapped or following value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("START 9223372036854775807 NO MINVALUE NO MAXVALUE CYCLE", long.MaxValue, 1L)]
    [Arguments("INCREMENT -1 START -9223372036854775808 CYCLE", long.MinValue, -1L)]
    [Arguments("INCREMENT -2 NO CYCLE", -1L, -3L)]
    [Arguments("MINVALUE -1 MAXVALUE 2", -1L, 0L)]
    public async Task Bounds(string options, long first, long second)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"{Create} {options}", CancellationToken.None);
        var signal = db.ExecuteReturningSignal(Advance);
        await Assert.That(async () => await db.Current.QuerySql(Read, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.Current.QuerySql(Advance, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        var initial = await signal.CollectArrayAsync();
        await Assert.That(initial[0]["nextval"]).IsEqualTo(first);
        var snapshot = db.Current;
        var next = await signal.CollectArrayAsync();
        await Assert.That(next[0]["nextval"]).IsEqualTo(second);
        var pinned = await snapshot.QuerySql(Read, CancellationToken.None).ToArrayAsync();
        await Assert.That(pinned[0]["id"]).IsEqualTo(first);
    }

    /// <summary>Switches between counters and rejects a stale writer without leaking its values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentCounters()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE other INCREMENT -1", token);
        const long second = 2;
        await Assert.That(async () => await db.WriteAsync(
            async (tx, cancellation) =>
            {
                _ = tx.NextValue("s");
                _ = tx.NextValue("other");
                _ = tx.NextValue("S");
                _ = await db.ExecuteReturningAsync(Advance, cancellation);
            },
            token)).Throws<InvalidOperationException>();
        _ = await db.WriteAsync(
            static async (tx, _) =>
            {
                await Assert.That(tx.NextValue("s")).IsEqualTo(second);
                await Assert.That(tx.NextValue("other")).IsEqualTo(-1L);
                await Assert.That(tx.NextValue("OTHER")).IsEqualTo(-second);
            },
            token);
        var rows = await db.Current.QuerySql(Read, token).ToArrayAsync();
        await Assert.That(rows[0]["id"]).IsEqualTo(second);
    }

    /// <summary>Rejects unresolved dependencies and protects staged defaults.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Catalog()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT DEFAULT nextval('s'))", token)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP SEQUENCE s", token)).Throws<KeyNotFoundException>();
        _ = await db.ExecuteSqlAsync(Create, token);
        await Assert.That(async () => await db.ExecuteSqlAsync(Create, token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE OR REPLACE SEQUENCE IF NOT EXISTS s", token)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync("CREATE OR REPLACE SEQUENCE s MAXVALUE 2", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1)", token);
        _ = await db.ExecuteSqlAsync("ALTER TABLE t ADD COLUMN id BIGINT DEFAULT nextval('s')", token);
        var rows = await db.Current.QuerySql("SELECT id FROM t", token).ToArrayAsync();
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        _ = await db.WriteAsync(
            static async (tx, cancellation) =>
            {
                await Assert.That(async () => await tx.ExecuteSqlAsync("INSERT INTO t (a) VALUES (2), (3)", cancellation)).Throws<InvalidOperationException>();
                var result = await tx.QuerySql("SELECT nextval('s') AS id", cancellation).ToArrayAsync(cancellation);
                const long last = 2;
                await Assert.That(result[0]["id"]).IsEqualTo(last);
            },
            token);
    }
}
