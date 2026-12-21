// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and concurrent changes to attached databases.</summary>
public sealed class SqlAttachmentCancellationTests
{
    /// <summary>Alias used by the fixture.</summary>
    private const string Alias = "scratch";

    /// <summary>Number of competing attachment attempts.</summary>
    private const int AttemptCount = 2;

    /// <summary>Pre-cancelled attachment and detachment leave the catalog unchanged.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelledAttachmentChangesDoNotChangeCatalog()
    {
        var primary = new Database();
        var attached = new Database();
        await using var connection = new DatabaseConnection(primary);
        var cancelled = new CancellationToken(true);
        var none = CancellationToken.None;

        await Assert.That(async () => await connection.AttachAsync(Alias, attached, false, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
        await Assert.That(async () => await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", cancelled)).Throws<OperationCanceledException>();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);

        await connection.AttachAsync(Alias, attached, false, none);
        await Assert.That(async () => await connection.DetachAsync(Alias, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("DETACH scratch", cancelled)).Throws<OperationCanceledException>();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(1);
        await connection.DetachAsync(Alias, none);
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
    }

    /// <summary>Pre-cancelled commands cannot mutate an attached database.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancelledCommandsDoNotWrite()
    {
        var primary = new Database();
        var attached = new Database();
        await using var connection = new DatabaseConnection(primary);
        var none = CancellationToken.None;
        var cancelled = new CancellationToken(true);
        await connection.AttachAsync(Alias, attached, false, none);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE scratch.items (id INTEGER PRIMARY KEY)", none);

        await Assert.That(async () => await connection.ExecuteSqlAsync("INSERT INTO scratch.items VALUES (1)", cancelled)).Throws<OperationCanceledException>();
        await Assert.That(async () => await connection.ExecuteReturningAsync("INSERT INTO scratch.items VALUES (2) RETURNING id", cancelled)).Throws<OperationCanceledException>();
        var rows = await connection.QuerySql("SELECT id FROM scratch.items", none).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Competing attachments with the same alias admit exactly one database.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConcurrentSameAliasAllowsOneAttachment()
    {
        var primary = new Database();
        var first = new Database();
        var second = new Database();
        await using var connection = new DatabaseConnection(primary);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready = 0;

        async Task<bool> AttemptAsync(Database database, string alias)
        {
            if (Interlocked.Increment(ref ready) == AttemptCount)
            {
                gate.SetResult();
            }

            await gate.Task;
            try
            {
                await connection.AttachAsync(alias, database, false, CancellationToken.None);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        var firstAttempt = Task.Run(() => AttemptAsync(first, Alias));
        var secondAttempt = Task.Run(() => AttemptAsync(second, "SCRATCH"));
        var results = await Task.WhenAll(firstAttempt, secondAttempt);
        await Assert.That(results[0] != results[1]).IsTrue();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(1);
        await connection.DetachAsync(Alias, CancellationToken.None);
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
    }
}
