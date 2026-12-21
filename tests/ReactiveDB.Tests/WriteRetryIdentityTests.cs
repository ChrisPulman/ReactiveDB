// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks database and attempt identities across retried writes.</summary>
public sealed class WriteRetryIdentityTests
{
    /// <summary>Number of allowed attempts.</summary>
    private const int MaximumAttempts = 2;

    /// <summary>Timeout in seconds.</summary>
    private const int TimeoutSeconds = 5;

    /// <summary>Independent handles retain distinct identities across separate writes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HandleIdentityIsStableAndAttemptIdentityIsUnique()
    {
        var first = new Database();
        var second = new Database();
        var options = new DatabaseWriteRetryOptions(MaximumAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(TimeoutSeconds));
        var firstA = await CaptureAsync(first, options);
        var secondA = await CaptureAsync(second, options);
        var firstB = await CaptureAsync(first, options);
        var secondB = await CaptureAsync(second, options);
        await Assert.That(firstA.DatabaseId).IsNotEqualTo(Guid.Empty);
        await Assert.That(secondA.DatabaseId).IsNotEqualTo(Guid.Empty);
        await Assert.That(firstA.DatabaseId).IsEqualTo(firstB.DatabaseId);
        await Assert.That(secondA.DatabaseId).IsEqualTo(secondB.DatabaseId);
        await Assert.That(firstA.DatabaseId).IsNotEqualTo(secondA.DatabaseId);
        Guid[] attempts = [firstA.AttemptId, secondA.AttemptId, firstB.AttemptId, secondB.AttemptId];
        await Assert.That(new HashSet<Guid>(attempts).Count).IsEqualTo(attempts.Length);
        foreach (var attempt in attempts)
        {
            await Assert.That(attempt).IsNotEqualTo(Guid.Empty);
        }

        await Assert.That(firstA.Number).IsEqualTo(1);
        await Assert.That(secondA.Number).IsEqualTo(1);
        await Assert.That(firstB.Number).IsEqualTo(1);
        await Assert.That(secondB.Number).IsEqualTo(1);
    }

    /// <summary>A conflict creates a new attempt identity while retaining the database identity.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConflictKeepsDatabaseIdentityButChangesAttemptIdentity()
    {
        var database = new Database();
        var options = new DatabaseWriteRetryOptions(MaximumAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(TimeoutSeconds));
        var observed = new List<(Guid DatabaseId, Guid AttemptId, int Number)>();
        _ = await database.WriteWithRetryAsync(
            async (_, attempt, token) =>
            {
                observed.Add((attempt.DatabaseId, attempt.AttemptId, attempt.Number));
                if (attempt.Number == 1)
                {
                    await database.WriteAsync(static (_, _) => ValueTask.CompletedTask, token);
                }
            },
            options,
            CancellationToken.None);
        await Assert.That(observed.Count).IsEqualTo(MaximumAttempts);
        await Assert.That(observed[0].Number).IsEqualTo(1);
        await Assert.That(observed[1].Number).IsEqualTo(MaximumAttempts);
        await Assert.That(observed[0].DatabaseId).IsNotEqualTo(Guid.Empty);
        await Assert.That(observed[0].DatabaseId).IsEqualTo(observed[1].DatabaseId);
        await Assert.That(observed[0].AttemptId).IsNotEqualTo(Guid.Empty);
        await Assert.That(observed[1].AttemptId).IsNotEqualTo(Guid.Empty);
        await Assert.That(observed[0].AttemptId).IsNotEqualTo(observed[1].AttemptId);
    }

    /// <summary>Captures identity information from one successful write.</summary>
    /// <param name="database">Database handle.</param>
    /// <param name="options">Retry policy.</param>
    /// <returns>The attempt metadata.</returns>
    private static async Task<(Guid DatabaseId, Guid AttemptId, int Number)> CaptureAsync(Database database, DatabaseWriteRetryOptions options)
    {
        (Guid DatabaseId, Guid AttemptId, int Number) captured = default;
        _ = await database.WriteWithRetryAsync(
            (_, attempt, _) =>
            {
                captured = (attempt.DatabaseId, attempt.AttemptId, attempt.Number);
                return ValueTask.CompletedTask;
            },
            options,
            CancellationToken.None);
        return captured;
    }
}
