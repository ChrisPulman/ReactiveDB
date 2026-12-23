// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks an actual deferred SQLite constraint failure rolls back all transactional writes.</summary>
public sealed class LiveRealDeferredForeignKeyTests
{
    /// <summary>SQLite constraint violation error code.</summary>
    private const int ConstraintCode = 19;

    /// <summary>A failure at commit rolls back earlier unrelated writes as well as the violating child.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeferredCommitFailureRollsBackCompleteTransaction()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE parent(id INTEGER PRIMARY KEY);"
            + "CREATE TABLE child(id INTEGER PRIMARY KEY,parent_id INTEGER REFERENCES parent(id) DEFERRABLE INITIALLY DEFERRED);"
            + "CREATE TABLE audit(id INTEGER PRIMARY KEY); INSERT INTO audit VALUES(1);");
        var connectionString = new SqliteConnectionStringBuilder(anchor.ConnectionString) { ForeignKeys = true }.ToString();
        var database = SqliteLive.Connect(() => new SqliteConnection(connectionString));
        var callbackFinished = false;
        var failure = await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
            {
                _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO audit VALUES(2)", null, token);
                _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO child VALUES(1,99)", null, token);
                callbackFinished = true;
            },
            CancellationToken.None)).Throws<SqliteException>();
        await Assert.That(callbackFinished).IsTrue();
        await Assert.That(failure!.SqliteErrorCode).IsEqualTo(ConstraintCode);
        var counts = await database.QueryAsync(
            static command => command.CommandText = "SELECT (SELECT COUNT(*) FROM audit) AS audits,(SELECT COUNT(*) FROM child) AS children",
            null,
            CancellationToken.None).SingleAsync();
        await Assert.That(counts["audits"]).IsEqualTo(1L);
        await Assert.That(counts["children"]).IsEqualTo(0L);
        await database.TransactionAsync(
            static async (session, token) =>
            {
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "INSERT INTO parent VALUES(99); INSERT INTO child VALUES(1,99); INSERT INTO audit VALUES(2)",
                    null,
                    token);
            },
            CancellationToken.None);
        var committed = await database.QueryAsync(
            static command => command.CommandText = "SELECT COUNT(*) AS n FROM child",
            null,
            CancellationToken.None).SingleAsync();
        await Assert.That(committed["n"]).IsEqualTo(1L);
    }
}
