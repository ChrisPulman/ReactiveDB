// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested savepoint rollback and session reuse against SQLite.</summary>
public sealed class LiveRealSavepointTests
{
    /// <summary>Nested and enclosing failures restore only their own work and leave the parent usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedRollbackAllowsParentAndTransactionReuse()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE events (id INTEGER PRIMARY KEY, label TEXT NOT NULL)");
        var database = LiveRealFixture.Database(anchor);
        await database.TransactionAsync(
            async (session, token) =>
            {
                await InsertAsync(session, "outer-before", token);
                await session.SavepointAsync(KeepScopeAsync, token);
                await Assert.That(async () => await session.SavepointAsync(RestoreScopeAsync, token)).Throws<InvalidOperationException>();
                await session.SavepointAsync(static (child, childToken) => InsertAsync(child, "root-reuse", childToken), token);
                await InsertAsync(session, "outer-after", token);
            },
            CancellationToken.None);

        var values = await database.QueryAsync(
            static command => command.CommandText = "SELECT label FROM events ORDER BY id",
            null,
            static record => record.GetString(0),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(",", values)).IsEqualTo("outer-before,keep-before,keep-after,keep-sibling,root-reuse,outer-after");
    }

    /// <summary>Rolls back an inner savepoint and continues using the enclosing savepoint.</summary>
    /// <param name="session">Enclosing savepoint session.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task KeepScopeAsync(RelationalSession session, CancellationToken token)
    {
        await InsertAsync(session, "keep-before", token);
        await Assert.That(async () => await session.SavepointAsync(
            static async (child, childToken) =>
            {
                await InsertAsync(child, "discard-inner", childToken);
                throw new InvalidOperationException("inner failure");
            }, token)).Throws<InvalidOperationException>();
        await InsertAsync(session, "keep-after", token);
        await session.SavepointAsync(static (child, childToken) => InsertAsync(child, "keep-sibling", childToken), token);
    }

    /// <summary>Rolls back a parent savepoint even after its nested child succeeded.</summary>
    /// <param name="session">Savepoint session.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">The test deliberately fails the enclosing scope.</exception>
    private static async Task RestoreScopeAsync(RelationalSession session, CancellationToken token)
    {
        await InsertAsync(session, "discard-parent", token);
        await session.SavepointAsync(static (child, childToken) => InsertAsync(child, "discard-nested", childToken), token);
        throw new InvalidOperationException("parent failure");
    }

    /// <summary>Inserts a parameterized label inside the current session.</summary>
    /// <param name="session">Current transaction or savepoint session.</param>
    /// <param name="label">Value to insert.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>The affected row count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<int> InsertAsync(RelationalSession session, string label, CancellationToken token) =>
        session.ExecuteAsync(
            static command => command.CommandText = "INSERT INTO events(label) VALUES (@label)",
            new Dictionary<string, object?> { ["@label"] = label },
            token);
}
