// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Verifies deferred scalar fields and the transition to general query inputs.</summary>
public sealed class SqlWriteValueTests
{
    /// <summary>Sequence definition.</summary>
    private const string Create = "CREATE SEQUENCE ids";

    /// <summary>Checks allocation, repeated reads, updates and explicit values in a reactive statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SequenceCallsInFields()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE jobs (id BIGINT PRIMARY KEY, revision BIGINT, note TEXT)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO jobs VALUES (1, currval('ids'), NULL)", token)).Throws<InvalidOperationException>();
        var rows = await db.ExecuteReturningSignal(
            "INSERT INTO jobs VALUES (nextval('ids'), CURRVAL ('IDS'), 'DEFAULT'), (nextval('ids'), currval('ids'), NULL) RETURNING id, revision").CollectArrayAsync();
        const long second = 2;
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["revision"]).IsEqualTo(1L);
        await Assert.That(rows[1]["id"]).IsEqualTo(second);
        await Assert.That(rows[1]["revision"]).IsEqualTo(second);
        var updated = await db.ExecuteReturningAsync("UPDATE jobs SET revision = nextval('ids') WHERE id = 1 RETURNING revision AS changed", token);
        const long third = 3;
        await Assert.That(updated[0]["changed"]).IsEqualTo(third);
        var copied = await db.ExecuteReturningAsync("UPDATE jobs SET revision = currval('ids') WHERE id = 2 RETURNING revision AS copied", token);
        await Assert.That(copied[0]["copied"]).IsEqualTo(third);
    }

    /// <summary>Reads a flushed sequence while another counter has a pending value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PendingAndStoredCounters()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Create, CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE SEQUENCE more START 5", CancellationToken.None);
        _ = await db.WriteAsync(
            static async (tx, _) =>
            {
                var first = tx.NextValue("ids");
                var other = tx.NextValue("more");
                await Assert.That(tx.CurrentValue("ids")).IsEqualTo(first);
                await Assert.That(tx.CurrentValue("more")).IsEqualTo(other);
            },
            CancellationToken.None);
    }

    /// <summary>Leaves modified VALUES sources to the query binder and rejects trailing junk.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueryModifiersAndSyntax()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (i INT DEFAULT 5)", token);
        var rows = await db.ExecuteReturningAsync("INSERT INTO t VALUES (1), (2) LIMIT 1 RETURNING i", token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["i"]).IsEqualTo(1);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO t VALUES (", token)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO t VALUES (DEFAULTs)", token)).Throws<FormatException>();
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE t SET i = DEFAULT extra", token)).Throws<FormatException>();
    }
}
