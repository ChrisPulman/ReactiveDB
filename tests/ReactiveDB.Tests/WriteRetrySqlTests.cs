// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL transaction behavior under explicit write retries.</summary>
public sealed class WriteRetrySqlTests
{
    /// <summary>Maximum number of callback invocations.</summary>
    private const int MaximumAttempts = 3;

    /// <summary>Balance column projected by the queries.</summary>
    private const string Amount = "amount";

    /// <summary>Time limit for a retry operation.</summary>
    private static readonly TimeSpan RetryTimeout = TimeSpan.FromSeconds(30);

    /// <summary>A stale SQL transaction retries against the winning commit and publishes only its fresh work.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConflictRetriesSqlAgainstFreshSnapshot()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE balances (id INTEGER PRIMARY KEY, amount INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO balances VALUES (1, 0)", CancellationToken.None);
        var observed = new List<object?>();
        var attempts = new List<int>();
        var initialVersion = database.Current.Version;
        var version = await database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                attempts.Add(attempt.Number);
                var row = await transaction.QuerySql("SELECT amount FROM balances WHERE id = 1", token).SingleAsync(token);
                observed.Add(row[Amount]);
                _ = await transaction.ExecuteSqlAsync("UPDATE balances SET amount = amount + 1 WHERE id = 1", token);
                if (attempt.Number == 1)
                {
                    _ = await database.ExecuteSqlAsync("UPDATE balances SET amount = 10 WHERE id = 1", token);
                }
            },
            new(MaximumAttempts, TimeSpan.Zero, RetryTimeout),
            CancellationToken.None);

        const int winnerValue = 10;
        const int finalValue = 11;
        const int expectedAttempts = 2;
        await Assert.That(attempts.Count).IsEqualTo(expectedAttempts);
        await Assert.That(attempts[0]).IsEqualTo(1);
        await Assert.That(attempts[1]).IsEqualTo(expectedAttempts);
        await Assert.That(observed[0]).IsEqualTo(0);
        await Assert.That(observed[1]).IsEqualTo(winnerValue);
        await Assert.That(version).IsEqualTo(initialVersion + expectedAttempts);
        await Assert.That(database.Current.Version).IsEqualTo(version);
        var result = await database.Current.QuerySql("SELECT amount FROM balances WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(result[Amount]).IsEqualTo(finalValue);
    }

    /// <summary>A SQL uniqueness violation is propagated without retry or partial publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstraintFailureDoesNotReplay()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, amount INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1, 0)", CancellationToken.None);
        var initialVersion = database.Current.Version;
        var calls = 0;
        var attemptNumber = 0;
        await Assert.That(async () => await database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                calls++;
                attemptNumber = attempt.Number;
                _ = await transaction.ExecuteSqlAsync("UPDATE items SET amount = 1 WHERE id = 1", token);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2)", token);
            },
            new(MaximumAttempts, TimeSpan.Zero, RetryTimeout),
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(attemptNumber).IsEqualTo(1);
        await Assert.That(database.Current.Version).IsEqualTo(initialVersion);
        var row = await database.Current.QuerySql("SELECT amount FROM items WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(row[Amount]).IsEqualTo(0);
    }
}
