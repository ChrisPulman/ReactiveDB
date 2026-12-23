// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks savepoint scopes drain escaped child operations before restoring parent admission.</summary>
public sealed class RelationalSavepointDrainTests
{
    /// <summary>Provider result for the gated child command.</summary>
    private const int AffectedCount = 7;

    /// <summary>An unfinished child command blocks restoration and parent work until drained.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnfinishedChildDrainsBeforeParentIsRestored()
    {
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new RecordingConnection { PendingCommand = completion.Task };
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        await database.TransactionAsync(
            async (parent, token) =>
            {
                Task<int>? pending = null;
                var savepoint = parent.SavepointAsync(
                    (child, childToken) =>
                    {
                        escaped = child;
                        pending = child.ExecuteAsync(static command => command.CommandText = "child pending", null, childToken);
                        return Task.CompletedTask;
                    },
                    token);
                try
                {
                    await Assert.That(savepoint.IsCompleted).IsFalse();
                    await Assert.That(pending is not null).IsTrue();
                    await Assert.That(connection.Commands[0].Disposed).IsFalse();
                    await Assert.That(connection.LastTransaction!.RolledBack).IsFalse();
                    await Assert.That(connection.Events.Exists(static value => value.StartsWith("Restore:", StringComparison.Ordinal))).IsFalse();
                    await Assert.That(() => parent.ExecuteAsync(
                        static command => command.CommandText = "parent overlap",
                        null,
                        token)).Throws<InvalidOperationException>();
                    await Assert.That(connection.Commands.Count).IsEqualTo(1);
                }
                finally
                {
                    _ = completion.TrySetResult(AffectedCount);
                }

                await Assert.That(async () => await savepoint).Throws<InvalidOperationException>();
                await Assert.That(await pending!).IsEqualTo(AffectedCount);
                await Assert.That(connection.Commands[0].Disposed).IsTrue();
                await Assert.That(connection.Events.Exists(static value => value.StartsWith("Restore:", StringComparison.Ordinal))).IsTrue();
                await Assert.That(() => escaped!.ExecuteAsync(
                    static command => command.CommandText = "expired child",
                    null,
                    token)).Throws<InvalidOperationException>();
                connection.PendingCommand = null;
                _ = await parent.ExecuteAsync(static command => command.CommandText = "parent restored", null, token);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
    }
}
