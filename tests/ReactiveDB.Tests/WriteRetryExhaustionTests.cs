// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks exhausted optimistic writes against an in-memory database.</summary>
public sealed class WriteRetryExhaustionTests
{
    /// <summary>Generous timeout for the finite-delay test.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>Maximum attempts in the successful retry case.</summary>
    private const int SuccessfulAttemptLimit = 2;

    /// <summary>Positive delay used in the successful retry case.</summary>
    private const int RetryDelayMilliseconds = 30;

    /// <summary>Conflicts on every attempt preserve only competing commits and report the final attempt.</summary>
    /// <param name="maximumAttempts">Maximum callback invocations.</param>
    /// <param name="delayMilliseconds">Configured delay between conflicts.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 0)]
    [Arguments(1, 30)]
    [Arguments(3, 0)]
    [Arguments(3, 30)]
    public async Task ConflictsExhaustAttempts(int maximumAttempts, int delayMilliseconds)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE changes (id INTEGER PRIMARY KEY)", CancellationToken.None);
        var initialVersion = database.Current.Version;
        var attempts = new List<DatabaseWriteAttempt>();
        var bases = new List<long>();
        var options = new DatabaseWriteRetryOptions(maximumAttempts, TimeSpan.FromMilliseconds(delayMilliseconds), TimeSpan.FromSeconds(TimeoutSeconds));
        var failure = await Assert.That(async () => await database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                attempts.Add(attempt);
                bases.Add(transaction.Basis.Version);
                var id = attempt.Number.ToString(CultureInfo.InvariantCulture);
                _ = await transaction.ExecuteSqlAsync($"INSERT INTO changes VALUES (-{id})", token);
                _ = await database.ExecuteSqlAsync($"INSERT INTO changes VALUES ({id})", token);
            },
            options,
            CancellationToken.None)).Throws<DatabaseWriteConflictException>();

        await Assert.That(attempts.Count).IsEqualTo(maximumAttempts);
        var identifiers = new HashSet<Guid>();
        for (var index = 0; index < attempts.Count; index++)
        {
            var attempt = attempts[index];
            await Assert.That(attempt.Number).IsEqualTo(index + 1);
            await Assert.That(attempt.BaseVersion).IsEqualTo(initialVersion + index);
            await Assert.That(bases[index]).IsEqualTo(attempt.BaseVersion);
            await Assert.That(attempt.AttemptId).IsNotEqualTo(Guid.Empty);
            await Assert.That(identifiers.Add(attempt.AttemptId)).IsTrue();
            await Assert.That(attempt.DatabaseId).IsNotEqualTo(Guid.Empty);
            await Assert.That(attempt.DatabaseId).IsEqualTo(attempts[0].DatabaseId);
        }

        await Assert.That(failure!.Attempt).IsEqualTo(attempts[^1]);
        await Assert.That(failure.LatestVersion).IsEqualTo(database.Current.Version);
        await Assert.That(database.Current.Version).IsEqualTo(initialVersion + maximumAttempts);
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM changes"))
            .IsEqualTo(maximumAttempts.ToString(CultureInfo.InvariantCulture));
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM changes WHERE id < 0")).IsEqualTo("0");
    }

    /// <summary>A positive retry delay permits a later fresh attempt to commit after a conflict.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DelayedRetryCommitsAfterConflict()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE changes (id INTEGER PRIMARY KEY)", CancellationToken.None);
        var initialVersion = database.Current.Version;
        var attempts = new List<DatabaseWriteAttempt>();
        var options = new DatabaseWriteRetryOptions(
            SuccessfulAttemptLimit,
            TimeSpan.FromMilliseconds(RetryDelayMilliseconds),
            TimeSpan.FromSeconds(TimeoutSeconds));
        var version = await database.WriteWithRetryAsync(
            async (transaction, attempt, token) =>
            {
                attempts.Add(attempt);
                var id = attempt.Number.ToString(CultureInfo.InvariantCulture);
                _ = await transaction.ExecuteSqlAsync($"INSERT INTO changes VALUES (-{id})", token);
                if (attempt.Number != 1)
                {
                    return;
                }

                _ = await database.ExecuteSqlAsync("INSERT INTO changes VALUES (1)", token);
            },
            options,
            CancellationToken.None);
        await Assert.That(attempts.Count).IsEqualTo(SuccessfulAttemptLimit);
        await Assert.That(attempts[1].Number).IsEqualTo(SuccessfulAttemptLimit);
        await Assert.That(attempts[1].BaseVersion).IsEqualTo(initialVersion + 1);
        await Assert.That(version).IsEqualTo(initialVersion + SuccessfulAttemptLimit);
        await Assert.That(database.Current.Version).IsEqualTo(version);
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM changes WHERE id = -1")).IsEqualTo("0");
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM changes WHERE id = -2")).IsEqualTo("1");
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM changes WHERE id = 1")).IsEqualTo("1");
    }
}
