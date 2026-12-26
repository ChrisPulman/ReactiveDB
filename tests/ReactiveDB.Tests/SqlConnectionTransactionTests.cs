// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Connection-scoped SQL transaction state and publication.</summary>
public sealed class SqlConnectionTransactionTests
{
    /// <summary>Expected pair length or second ordinal.</summary>
    private const int Pair = 2;

    /// <summary>Shared catalog setup.</summary>
    private const string Create = "CREATE TABLE items (id BIGINT PRIMARY KEY)";

    /// <summary>Ordered inspection.</summary>
    private const string Read = "SELECT id FROM items ORDER BY id";

    /// <summary>First staged write.</summary>
    private const string Insert = "INSERT INTO items VALUES (1)";

    /// <summary>Explicit transaction opener.</summary>
    private const string Begin = "BEGIN";

    /// <summary>Explicit publication.</summary>
    private const string Commit = "COMMIT";

    /// <summary>Explicit discard.</summary>
    private const string Rollback = "ROLLBACK";

    /// <summary>Staged changes are private and share one transaction clock.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PrivateUntilCommit()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var first = new DatabaseConnection(database);
        await using var second = new DatabaseConnection(database);
        _ = await first.ExecuteSqlAsync(" /*scope*/ START TRANSACTION;", token);
        _ = await first.ExecuteSqlAsync(Create, token);
        var rows = await first.ExecuteReturningAsync("INSERT INTO items VALUES (1) RETURNING id", token);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(first.InTransaction).IsTrue();
        await Assert.That(second.InTransaction).IsFalse();
        await Assert.That(async () => await second.QuerySql(Read, token).ToArrayAsync()).Throws<KeyNotFoundException>();
        var result = await first.ExecuteScriptAsync("SELECT txid_current() AS tx; SELECT id FROM items; SELECT txid_current() AS tx", token);
        await Assert.That(result[0].Rows[0]["tx"]).IsEqualTo(result[2].Rows[0]["tx"]);
        await Assert.That(result[1].Rows[0]["id"]).IsEqualTo(1L);
        _ = await first.ExecuteSqlAsync(Commit, token);
        await Assert.That(first.InTransaction).IsFalse();
        await Assert.That(database.Current.Version).IsEqualTo(1L);
        await Assert.That((await second.QuerySql(Read, token).SingleAsync())["id"]).IsEqualTo(1L);
    }

    /// <summary>State errors do not replace an existing frame.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidControlsAndCancellation()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.ExecuteSqlAsync(Commit, token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("BEGIN bad", token)).Throws<ArgumentException>();
        _ = await connection.ExecuteScriptAsync("BEGIN; CREATE TABLE items (id BIGINT)", token);
        await Assert.That(async () => await connection.ExecuteSqlAsync(Begin, token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync(Commit, new(true))).Throws<OperationCanceledException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("INSERT INTO unknown VALUES (1)", token)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("BAD", token)).Throws<FormatException>();
        await Assert.That(await connection.ExecuteSqlAsync(Insert, token)).IsEqualTo(1L);
        var result = await connection.ExecuteScriptAsync("ABORT; SELECT 1 AS ok", token);
        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(connection.InTransaction).IsFalse();
        await Assert.That(async () => await connection.ExecuteSqlAsync(Rollback, token)).Throws<InvalidOperationException>();
    }

    /// <summary>A failed statement blocks work until a live savepoint restores it.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SavepointRecovery()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteScriptAsync($"BEGIN; {Create}; {Insert}; SAVEPOINT s", token);
        _ = await connection.ExecuteScriptAsync("INSERT INTO items VALUES (2); SAVEPOINT s; SAVEPOINT child", token);
        await Assert.That(async () => await connection.ExecuteSqlAsync("INSERT INTO items VALUES (3),(1)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.QuerySql(Read, token).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync(Commit, token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("ROLLBACK TO missing", token)).Throws<ArgumentException>();
        _ = await connection.ExecuteSqlAsync("ROLLBACK TO SAVEPOINT S", token);
        await Assert.That(await connection.QuerySql(Read, token).CountAsync()).IsEqualTo(Pair);
        await Assert.That(async () => await connection.ExecuteSqlAsync("RELEASE child", token)).Throws<ArgumentException>();
        _ = await connection.ExecuteScriptAsync("RELEASE s; ROLLBACK TO s; ROLLBACK TO s; COMMIT", token);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, Read)).IsEqualTo("1");
    }

    /// <summary>A competing commit cannot be overwritten or retried on the stale snapshot.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConflictRequiresRollback()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteScriptAsync($"{Create}; BEGIN; {Insert}; SAVEPOINT s", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", token);
        await Assert.That((await connection.QuerySql(Read, token).SingleAsync())["id"]).IsEqualTo(1L);
        await Assert.That(async () => await connection.ExecuteSqlAsync(Commit, token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("ROLLBACK TO s", token)).Throws<ArgumentException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync(Insert, token)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync(Rollback, token);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, Read)).IsEqualTo("2");
        _ = await connection.ExecuteScriptAsync($"BEGIN; {Insert}; COMMIT", token);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, Read)).IsEqualTo("1;2");
    }

    /// <summary>Disposal drops pending changes while journal and checkpoint retain committed rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReplayAndCheckpoint()
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "scope.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync(Create, token);
                await using var connection = new DatabaseConnection(file);
                _ = await connection.ExecuteSqlAsync(Begin, token);
                _ = await connection.ExecuteSqlAsync(Insert, token);
                _ = await connection.ExecuteSqlAsync(Commit, token);
                _ = await connection.ExecuteScriptAsync("BEGIN; INSERT INTO items VALUES (2)", token);
                await connection.DisposeAsync();
                await Assert.That(connection.InTransaction).IsFalse();
                await Assert.That(async () => await connection.ExecuteScriptAsync("SELECT 1", token)).Throws<ObjectDisposedException>();
            }

            await using (var replay = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await Assert.That(await SqlCriterionRows.ReadAsync(replay.Current, Read)).IsEqualTo("1");
                await replay.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That(await SqlCriterionRows.ReadAsync(restored.Current, Read)).IsEqualTo("1");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Attachment writes and catalog switching cannot bypass the private writer.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CatalogGuard()
    {
        var token = CancellationToken.None;
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("archive", new Database(), false, token);
        _ = await connection.ExecuteSqlAsync(Begin, token);
        await Assert.That(async () => await connection.ExecuteSqlAsync("CREATE TABLE archive.t (id INT)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.DetachAsync("archive", token)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync(Rollback, token);
        _ = await connection.ExecuteSqlAsync("USE archive", token);
        await Assert.That(async () => await connection.ExecuteSqlAsync(Begin, token)).Throws<InvalidOperationException>();
    }
}
