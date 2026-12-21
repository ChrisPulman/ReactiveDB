// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optimistic retries against in-memory snapshot publication.</summary>
public sealed class WriteRetryMemoryTests
{
    /// <summary>Forces a conflict and verifies discarded staging, fresh metadata and atomic observation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConflictedAttemptIsDiscardedAndRetriesFreshSnapshot()
    {
        const int maximumAttempts = 2;
        const int winningRow = 10;
        const int discardedRow = 11;
        const int retriedRow = 12;
        var definition = new TableDefinition<int, int>("retry_rows", static value => value);
        var database = new Database();
        _ = await database.WriteAsync(
            (transaction, token) =>
            {
                _ = transaction.Create(definition);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        var original = database.Current;
        var attempts = new List<DatabaseWriteAttempt>();
        await using var observer = database.WatchAsync(CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await observer.MoveNextAsync()).IsTrue();
        await Assert.That(observer.Current.Version).IsEqualTo(original.Version);
        var pending = observer.MoveNextAsync();
        var version = await database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                attempts.Add(attempt);
                await Assert.That(attempt.BaseVersion).IsEqualTo(transaction.Basis.Version);
                if (attempt.Number == 1)
                {
                    _ = await transaction.Open(definition).InsertAsync([discardedRow], token);
                    _ = await database.WriteAsync(
                        async (winner, innerToken) =>
                        {
                            _ = await winner.Open(definition).InsertAsync([winningRow], innerToken);
                        },
                        token);
                    await Assert.That(await pending).IsTrue();
                    await Assert.That(observer.Current.Open(definition).Current.Rows.ContainsKey(discardedRow)).IsFalse();
                    await Assert.That(observer.Current.Open(definition).Current.Rows.ContainsKey(winningRow)).IsTrue();
                    pending = observer.MoveNextAsync();
                }
                else
                {
                    await Assert.That(transaction.Basis.Open(definition).Current.Rows.ContainsKey(winningRow)).IsTrue();
                    await Assert.That(transaction.Open(definition).Current.Rows.ContainsKey(discardedRow)).IsFalse();
                    _ = await transaction.Open(definition).InsertAsync([retriedRow], token);
                }
            },
            new(maximumAttempts, TimeSpan.Zero, TimeSpan.FromMinutes(1)),
            CancellationToken.None);
        await Assert.That(await pending).IsTrue();
        await Assert.That(observer.Current.Version).IsEqualTo(version);
        await Assert.That(version).IsEqualTo(original.Version + maximumAttempts);
        await CheckAttemptsAsync(attempts, original.Version, maximumAttempts);
        await Assert.That(database.Current.Open(definition).Current.Rows.Count).IsEqualTo(maximumAttempts);
        await Assert.That(database.Current.Open(definition).Current.Rows.ContainsKey(discardedRow)).IsFalse();
        await Assert.That(database.Current.Open(definition).Current.Rows.ContainsKey(retriedRow)).IsTrue();
        await Assert.That(original.Open(definition).Current.Rows.IsEmpty).IsTrue();
    }

    /// <summary>Checks callback identities and their snapshot versions.</summary>
    /// <param name="attempts">Recorded callbacks.</param>
    /// <param name="baseVersion">Initial version.</param>
    /// <param name="maximumAttempts">Expected callback count.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAttemptsAsync(List<DatabaseWriteAttempt> attempts, long baseVersion, int maximumAttempts)
    {
        await Assert.That(attempts.Count).IsEqualTo(maximumAttempts);
        await Assert.That(attempts[0].Number).IsEqualTo(1);
        await Assert.That(attempts[1].Number).IsEqualTo(maximumAttempts);
        await Assert.That(attempts[0].DatabaseId).IsNotEqualTo(Guid.Empty);
        await Assert.That(attempts[1].DatabaseId).IsEqualTo(attempts[0].DatabaseId);
        await Assert.That(attempts[0].AttemptId).IsNotEqualTo(Guid.Empty);
        await Assert.That(attempts[1].AttemptId).IsNotEqualTo(Guid.Empty);
        await Assert.That(attempts[1].AttemptId).IsNotEqualTo(attempts[0].AttemptId);
        await Assert.That(attempts[0].BaseVersion).IsEqualTo(baseVersion);
        await Assert.That(attempts[1].BaseVersion).IsEqualTo(baseVersion + 1);
    }
}
