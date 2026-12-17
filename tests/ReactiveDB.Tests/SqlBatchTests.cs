// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Exercises atomic SQL scripts.</summary>
public sealed class SqlBatchTests
{
    /// <summary>Commits data and handles quotes and comments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Commit()
    {
        var db = new Database();
        const string script = "/* start */BEGIN TRANSACTION; CREATE TABLE items (id BIGINT PRIMARY KEY, name TEXT); -- comment;\n"
            + "INSERT INTO items VALUES (1, 'a;''b'); COMMIT;";
        var affected = await db.ExecuteBatchAsync(script, CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT name FROM items", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["name"]).IsEqualTo("a;'b");
        await Assert.That(db.Current.Version).IsEqualTo(1L);
        await Assert.That(await db.ExecuteBatchAsync("; -- eof", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await db.ExecuteBatchAsync("BEGIN;COMMIT", CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Discards DDL on explicit rollback or errors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RollbackAndFailure()
    {
        var db = new Database();
        await Assert.That(await db.ExecuteBatchAsync("BEGIN; CREATE TABLE items (id BIGINT); ROLLBACK", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(db.Current.Version).IsEqualTo(0L);
        await Assert.That(async () => await db.ExecuteBatchAsync("CREATE TABLE items (id BIGINT); INVALID", CancellationToken.None)).Throws<Exception>();
        await Assert.That(db.Current.Version).IsEqualTo(0L);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await db.ExecuteBatchAsync("CREATE TABLE items (id BIGINT)", cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects malformed scripts before publication.</summary>
    /// <param name="sql">The malformed script.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("BEGIN")]
    [Arguments("BEGIN;CREATE TABLE items (id BIGINT)")]
    [Arguments("BEGIN;ROLLBACK;COMMIT;COMMIT")]
    [Arguments("'unfinished")]
    [Arguments("/* unfinished")]
    [Arguments("COMMIT")]
    [Arguments("CREATE TABLE \"a;\"\"b\" (id BIGINT)")]
    public async Task Invalid(string sql)
    {
        var db = new Database();
        await Assert.That(async () => await db.ExecuteBatchAsync(sql, CancellationToken.None)).Throws<Exception>();
        await Assert.That(db.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Guards null arguments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Nulls()
    {
        await Assert.That(static async () => await ((Database)null!).ExecuteBatchAsync(string.Empty, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await ((DatabaseFile)null!).ExecuteBatchAsync(string.Empty, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await new Database().ExecuteBatchAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Persists committed scripts and discards rollbacks.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task File()
    {
        var path = Path.Combine(Path.GetTempPath(), $"batch-{Guid.NewGuid():N}.dbrx");
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await db.ExecuteBatchAsync("CREATE TABLE items (id BIGINT); INSERT INTO items VALUES (1)", CancellationToken.None)).IsEqualTo(1L);
                await Assert.That(await db.ExecuteBatchAsync("BEGIN; INSERT INTO items VALUES (2); ROLLBACK", CancellationToken.None)).IsEqualTo(0L);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var rows = await reopened.Current.QuerySql("SELECT * FROM items", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(1);
        }
        finally
        {
            System.IO.File.Delete(path);
            System.IO.File.Delete($"{path}.wal");
        }
    }
}
