// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies private catalog overlays and shared publication by pooled borrowers.</summary>
public sealed class PooledCatalogTests
{
    /// <summary>Fixture expected pair.</summary>
    private const long ExpectedPair = 2L;

    /// <summary>Publish a transaction.</summary>
    private const string Commit = "COMMIT";

    /// <summary>Begin an explicit transaction.</summary>
    private const string Begin = "BEGIN";

    /// <summary>Private state inherits storage protection and rejects canceled or stale local commits.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ProtectionCancellationAndLocalConflict()
    {
        var token = CancellationToken.None;
        var database = new Database();
        database.Current.RandomState.MarkProtected();
        using var session = new PooledSession(database, null);
        var catalog = new PooledCatalog(session);
        var staged = new DatabaseTransaction(catalog.Current, false);
        await Assert.That(catalog.State.ProtectTemporary).IsTrue();
        await Assert.That(catalog.State.Encrypted).IsFalse();
        _ = await database.ExecuteSqlAsync("CREATE TABLE newer (id BIGINT)", token);
        await Assert.That(async () => await catalog.CommitAsync(staged, token)).Throws<InvalidOperationException>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await catalog.CommitAsync(staged, canceled.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await catalog.ExecuteSqlAsync("CREATE TABLE invalid (", token)).Throws<FormatException>();
        _ = await catalog.ExecuteSqlAsync("SET VARIABLE n = 1", token);
        _ = await catalog.ExecuteSqlAsync("CREATE TABLE gone (id BIGINT)", token);
        _ = await catalog.ExecuteSqlAsync("DROP TABLE gone", token);
        await Assert.That(database.Current.Tables.ContainsKey("gone")).IsFalse();
    }

    /// <summary>Host temporary objects survive borrower publications without becoming visible.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task HostTemporaryObjectsRemainPrivate()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TEMP TABLE host_only (id BIGINT)", token);
        _ = await database.ExecuteSqlAsync("CREATE TEMP MACRO host_macro(x) AS x", token);
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var lease = await pool.RentAsync();
        await Assert.That(async () => await lease.QuerySql("SELECT * FROM host_only", token).ToArrayAsync()).Throws<KeyNotFoundException>();
        _ = await lease.ExecuteSqlAsync("CREATE TEMP TABLE private_items (id BIGINT)", token);
        _ = await lease.ExecuteSqlAsync("CREATE TEMP VIEW private_view AS SELECT id FROM private_items", token);
        _ = await lease.ExecuteSqlAsync("CREATE TEMP MACRO private_macro(x) AS x + 1", token);
        var version = database.Current.Version;
        _ = await lease.ExecuteSqlAsync("INSERT INTO private_items VALUES (1)", token);
        await Assert.That(database.Current.Version).IsEqualTo(version);
        _ = await lease.ExecuteSqlAsync("CREATE TABLE shared_items (id BIGINT)", token);
        await Assert.That((await database.Current.QuerySql("SELECT count(*) AS n FROM host_only", token).SingleAsync())["n"]).IsEqualTo(0L);
        await Assert.That((await database.Current.QuerySql("SELECT host_macro(1) AS n", token).SingleAsync())["n"]).IsEqualTo(1);
        await Assert.That((await lease.QuerySql("SELECT private_macro(id) AS n FROM private_view", token).SingleAsync())["n"]).IsEqualTo(ExpectedPair);
        await Assert.That(async () => await database.Current.QuerySql("SELECT * FROM private_items", token).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Explicit commits publish once, preserve returning values and reject stale bases.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExplicitCommitConflictsAndReturning()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var lease = await pool.RentAsync();
        _ = await lease.ExecuteSqlAsync("CREATE TABLE items (id BIGINT)", token);
        _ = await lease.ExecuteSqlAsync(Begin, token);
        var rows = await lease.ExecuteReturningAsync("INSERT INTO items VALUES (1) RETURNING id", token);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        _ = await lease.ExecuteSqlAsync(Commit, token);
        _ = await lease.ExecuteSqlAsync("SET VARIABLE v = (SELECT count(*) FROM items)", token);
        await Assert.That((await lease.QuerySql("SELECT getvariable('v') AS n", token).SingleAsync())["n"]).IsEqualTo(1L);
        _ = await lease.ExecuteSqlAsync(Begin, token);
        _ = await lease.ExecuteSqlAsync("INSERT INTO items VALUES (2)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (3)", token);
        await Assert.That(async () => await lease.ExecuteSqlAsync(Commit, token)).Throws<InvalidOperationException>();
        _ = await lease.ExecuteSqlAsync("ROLLBACK", token);
        await Assert.That((await lease.QuerySql("SELECT count(*) AS n FROM items", token).SingleAsync())["n"]).IsEqualTo(ExpectedPair);
    }

    /// <summary>Temporary foreign keys stay private while shared constraints remain active.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task TemporaryForeignKeysStayPrivate()
    {
        var database = new Database();
        await using var pool = new DatabaseConnectionPool(database, 1);
        var lease = await pool.RentAsync();
        _ = await lease.ExecuteSqlAsync("CREATE TABLE parent (id INTEGER PRIMARY KEY)", default);
        _ = await lease.ExecuteSqlAsync("CREATE TABLE child (id INTEGER PRIMARY KEY, pid INTEGER REFERENCES parent(id))", default);
        _ = await lease.ExecuteSqlAsync("CREATE TEMP TABLE scratch (id INTEGER PRIMARY KEY, pid INTEGER REFERENCES parent(id))", default);
        _ = await lease.ExecuteSqlAsync("INSERT INTO parent VALUES (1)", default);
        _ = await lease.ExecuteSqlAsync("INSERT INTO scratch VALUES (1, 1)", default);
        await Assert.That(async () => await lease.ExecuteSqlAsync("DELETE FROM parent", default)).Throws<InvalidOperationException>();
        await lease.DisposeAsync();
        await using var next = await pool.RentAsync();
        _ = await next.ExecuteSqlAsync("DELETE FROM parent", default);
        await Assert.That(async () => await next.ExecuteSqlAsync("INSERT INTO child VALUES (1, 1)", default)).Throws<InvalidOperationException>();
    }

    /// <summary>Durable writes preserve encryption state and exclude borrower temporary tables.</summary>
    /// <param name="encrypted">Whether the shared file is encrypted.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FileWritesRemainDurable(bool encrypted)
    {
        var token = CancellationToken.None;
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using (var file = await EncryptedFixture.OpenAsync(fixture.Database, encrypted ? ring : null))
        {
            await using var direct = new DatabaseConnection(file);
            _ = await direct.ExecuteSqlAsync(Begin, token);
            _ = await direct.ExecuteSqlAsync("CREATE TABLE direct_items (id BIGINT)", token);
            _ = await direct.ExecuteSqlAsync(Commit, token);
            await using var pool = new DatabaseConnectionPool(file, 1);
            await using var lease = await pool.RentAsync();
            await Assert.That(await lease.QuerySql("SELECT * FROM direct_items", token).CountAsync()).IsEqualTo(0);
            _ = await lease.ExecuteSqlAsync("CREATE TEMP TABLE local_items (id BIGINT)", token);
            _ = await lease.ExecuteSqlAsync("CREATE TABLE items (id BIGINT PRIMARY KEY)", token);
            _ = await lease.ExecuteSqlAsync(Begin, token);
            _ = await lease.ExecuteSqlAsync("INSERT INTO items VALUES (2)", token);
            _ = await lease.ExecuteSqlAsync("ROLLBACK", token);
            var rows = await lease.ExecuteReturningAsync("INSERT INTO items VALUES (1) RETURNING id", token);
            await Assert.That(rows[0]["id"]).IsEqualTo(1L);
            await Assert.That(file.Current.RandomState.Encrypted).IsEqualTo(encrypted);
            await file.CheckpointAsync(token);
        }

        await using var reopened = await EncryptedFixture.OpenAsync(fixture.Database, encrypted ? ring : null);
        await Assert.That((await reopened.Current.QuerySql("SELECT id FROM items", token).SingleAsync())["id"]).IsEqualTo(1L);
        await Assert.That(async () => await reopened.Current.QuerySql("SELECT * FROM local_items", token).ToArrayAsync()).Throws<KeyNotFoundException>();
    }
}
