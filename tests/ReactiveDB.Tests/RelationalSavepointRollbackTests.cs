// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks failed nested work is restored before its enclosing transaction continues.</summary>
public sealed class RelationalSavepointRollbackTests
{
    /// <summary>Provider event prefix for savepoint creation.</summary>
    private const string SavePrefix = "Save:";

    /// <summary>Provider event prefix for savepoint restoration.</summary>
    private const string RestorePrefix = "Restore:";

    /// <summary>Provider event prefix for savepoint release.</summary>
    private const string ReleasePrefix = "Release:";

    /// <summary>Provider event for a command execution.</summary>
    private const string Execute = "ExecuteNonQuery";

    /// <summary>Provider event for transaction commit.</summary>
    private const string Commit = "Commit";

    /// <summary>Provider event for transaction rollback.</summary>
    private const string Rollback = "Rollback";

    /// <summary>Command issued inside the failed savepoint.</summary>
    private const string ChildWrite = "child write";

    /// <summary>Number of commands after successful continuation.</summary>
    private const int CommandCount = 2;

    /// <summary>A caught callback failure restores and releases the savepoint before another parent write commits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CaughtFailureRestoresAndParentCommits()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var failure = new InvalidOperationException("child failure");
        Exception? observed = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                observed = await Assert.That(async () => await session.SavepointAsync(
                    async (nested, nestedToken) =>
                    {
                        _ = await nested.ExecuteAsync(static command => command.CommandText = ChildWrite, null, nestedToken);
                        throw failure;
                    }, token)).Throws<InvalidOperationException>();
                _ = await session.ExecuteAsync(static command => command.CommandText = "parent write", null, token);
            }, CancellationToken.None);

        await Assert.That(observed).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands.Count).IsEqualTo(CommandCount);
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo(ChildWrite);
        await Assert.That(connection.Commands[1].CommandText).IsEqualTo("parent write");
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.Commands[1].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await CheckEventsAsync(connection, committed: true);
    }

    /// <summary>An uncaught callback failure preserves the original exception and rolls back the parent transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UncaughtFailureRollsBackParent()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var failure = new InvalidOperationException("child failure");
        var observed = await Assert.That(async () => await database.TransactionAsync(
            async (session, token) => await session.SavepointAsync(
                async (nested, nestedToken) =>
                {
                    _ = await nested.ExecuteAsync(static command => command.CommandText = ChildWrite, null, nestedToken);
                    throw failure;
                }, token), CancellationToken.None)).Throws<InvalidOperationException>();

        await Assert.That(observed).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await CheckEventsAsync(connection, committed: false);
    }

    /// <summary>Checks the same generated name is restored and released in the required order.</summary>
    /// <param name="connection">Provider event source.</param>
    /// <param name="committed">Whether the parent continued to commit.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckEventsAsync(RecordingConnection connection, bool committed)
    {
        var events = new List<string>();
        var save = string.Empty;
        var saveCount = 0;
        foreach (var item in connection.Events)
        {
            if (!Tracked(item))
            {
                continue;
            }

            events.Add(item);
            if (!item.StartsWith(SavePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            save = item;
            saveCount++;
        }

        await Assert.That(saveCount).IsEqualTo(1);
        var name = save[SavePrefix.Length..];
        await Assert.That(name).IsNotEqualTo(string.Empty);
        string[] expected = committed
            ? [save, Execute, $"{RestorePrefix}{name}", $"{ReleasePrefix}{name}", Execute, Commit]
            : [save, Execute, $"{RestorePrefix}{name}", $"{ReleasePrefix}{name}", Rollback];
        await Assert.That(events).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Identifies transaction and savepoint events relevant to the ordering assertion.</summary>
    /// <param name="item">Provider event.</param>
    /// <returns>Whether the event should be compared.</returns>
    private static bool Tracked(string item) => item.StartsWith(SavePrefix, StringComparison.Ordinal)
        || item.StartsWith(RestorePrefix, StringComparison.Ordinal) || item.StartsWith(ReleasePrefix, StringComparison.Ordinal)
        || item is Execute or Commit or Rollback;
}
