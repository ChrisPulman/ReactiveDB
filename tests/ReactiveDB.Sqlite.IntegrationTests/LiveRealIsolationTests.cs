// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks explicit isolation requests against the real SQLite provider.</summary>
public sealed class LiveRealIsolationTests
{
    /// <summary>Checks the provider's read-uncommitted setting inside a scoped transaction and its committed writes.</summary>
    /// <param name="isolation">Explicit supported isolation request.</param>
    /// <param name="expectedFlag">SQLite read_uncommitted value in the transaction.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(IsolationLevel.Serializable, 0L)]
    [Arguments(IsolationLevel.ReadUncommitted, 1L)]
    public async Task ExplicitIsolationAppliesToProviderTransaction(IsolationLevel isolation, long expectedFlag)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE isolation_rows(id INTEGER PRIMARY KEY)");
        var database = LiveRealFixture.Database(anchor);
        await database.TransactionAsync(
            isolation,
            async (session, token) =>
            {
                var setting = await session.QueryAsync(static command => command.CommandText = "PRAGMA read_uncommitted", null, token).SingleAsync(token);
                await Assert.That(setting["read_uncommitted"]).IsEqualTo(expectedFlag);
                _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO isolation_rows VALUES(1)", null, token);
            },
            CancellationToken.None);

        var row = await database.QueryAsync(static command => command.CommandText = "SELECT id FROM isolation_rows", null, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1L);
    }

    /// <summary>Checks defined but unsupported isolation levels fail before invoking application code.</summary>
    /// <param name="isolation">Isolation rejected by Microsoft.Data.Sqlite.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(IsolationLevel.Snapshot)]
    [Arguments(IsolationLevel.Chaos)]
    public async Task UnsupportedProviderIsolationDoesNotInvokeCallback(IsolationLevel isolation)
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE isolation_rows(id INTEGER PRIMARY KEY)");
        var database = LiveRealFixture.Database(anchor);
        var called = false;
        await Assert.That(async () => await database.TransactionAsync(
            isolation,
            (_, _) =>
            {
                called = true;
                return Task.CompletedTask;
            },
            CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(called).IsFalse();
        await database.TransactionAsync(
            IsolationLevel.Serializable,
            static async (session, token) =>
            {
                _ = await session.ExecuteAsync(static command => command.CommandText = "INSERT INTO isolation_rows VALUES(1)", null, token);
            },
            CancellationToken.None);
        var row = await database.QueryAsync(static command => command.CommandText = "SELECT id FROM isolation_rows", null, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1L);
    }
}
