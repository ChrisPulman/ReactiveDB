// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks adapter savepoints when a driver omits capability metadata.</summary>
public sealed class RelationalServerSavepointTests
{
    /// <summary>Verifies nested names, parameter binding and rollback to the inner scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlServerBindsNestedSavepointNames()
    {
        const int commandCount = 3;
        const int restoreIndex = 2;
        const string save = "SAVE TRANSACTION @point";
        var connection = new RecordingConnection();
        var database = SqlServerLive.Connect(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                connection.LastTransaction!.SavepointsEnabled = false;
                await session.SavepointAsync(
                    async (parent, outerToken) =>
                    {
                        var failure = new InvalidOperationException("inner failure");
                        var actual = await Assert.That(() => parent.SavepointAsync((_, _) => Task.FromException(failure), outerToken)).Throws<InvalidOperationException>();
                        await Assert.That(actual).IsSameReferenceAs(failure);
                    },
                    token);
            },
            CancellationToken.None);

        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        var commands = connection.Commands;
        await Assert.That(commands.Count).IsEqualTo(commandCount);
        await Assert.That(commands[0].CommandText).IsEqualTo(save);
        await Assert.That(commands[1].CommandText).IsEqualTo(save);
        await Assert.That(commands[restoreIndex].CommandText).IsEqualTo("ROLLBACK TRANSACTION @point");
        var outer = commands[0].ExecutionParameters[0][0];
        var inner = commands[1].ExecutionParameters[0][0];
        await Assert.That(inner).IsNotEqualTo(outer);
        await Assert.That(commands[restoreIndex].ExecutionParameters[0][0]).IsEqualTo(inner);
    }

    /// <summary>Verifies that the MySQL adapter uses the driver's named savepoint operations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MySqlReleasesSuccessfulChild()
    {
        var connection = new RecordingConnection();
        var database = MySqlLive.Connect(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                connection.LastTransaction!.SavepointsEnabled = false;
                await session.SavepointAsync(static (_, _) => Task.CompletedTask, token);
            },
            CancellationToken.None);

        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Events.Exists(static item => item.StartsWith("Release:", StringComparison.Ordinal))).IsTrue();
    }
}
