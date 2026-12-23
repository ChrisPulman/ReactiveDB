// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks transaction behavior against a real in-memory SQLite provider.</summary>
public sealed class LiveRealTransactionTests
{
    /// <summary>Expected number of committed rows.</summary>
    private const int CommittedCount = 2;

    /// <summary>Second committed identifier.</summary>
    private const long SecondId = 2;

    /// <summary>Commits successful writes and rolls back every write after a provider constraint failure.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task CommitAndConstraintFailureAreAtomic()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE entries(id INTEGER PRIMARY KEY, label TEXT NOT NULL)");
        var database = LiveRealFixture.Database(anchor);
        await database.TransactionAsync(CommitAsync, CancellationToken.None);

        await Assert.That(async () => await database.TransactionAsync(FailAsync, CancellationToken.None)).Throws<SqliteException>();

        var persisted = await database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM entries ORDER BY id",
            null,
            static record => record.GetInt64(0),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(persisted.Length).IsEqualTo(CommittedCount);
        await Assert.That(persisted[0]).IsEqualTo(1L);
        await Assert.That(persisted[1]).IsEqualTo(SecondId);
    }

    /// <summary>Writes and reads rows within a successful transaction.</summary>
    /// <param name="session">Active transaction session.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Completion of the transaction callback.</returns>
    private static async Task CommitAsync(RelationalSession session, CancellationToken token)
    {
        _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO entries VALUES (1, 'first')", null, token);
        _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO entries VALUES (2, 'second')", null, token);
        var seen = await session.QueryAsync(
            static command => command.CommandText = "SELECT id FROM entries ORDER BY id",
            null,
            static record => record.GetInt64(0),
            token).ToArrayAsync(token);
        await Assert.That(seen.Length).IsEqualTo(CommittedCount);
        await Assert.That(seen[0]).IsEqualTo(1L);
        await Assert.That(seen[1]).IsEqualTo(SecondId);
    }

    /// <summary>Writes a row then triggers a primary-key constraint failure.</summary>
    /// <param name="session">Active transaction session.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Completion of the transaction callback.</returns>
    private static async Task FailAsync(RelationalSession session, CancellationToken token)
    {
        _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO entries VALUES (3, 'temporary')", null, token);
        _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO entries VALUES (1, 'duplicate')", null, token);
    }
}
