// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested relational savepoint ordering and session ownership.</summary>
public sealed class RelationalSavepointNestedTests
{
    /// <summary>Savepoint creation event prefix.</summary>
    private const string Save = "Save:";

    /// <summary>Savepoint release event prefix.</summary>
    private const string Release = "Release:";

    /// <summary>Savepoint rollback event prefix.</summary>
    private const string Restore = "Restore:";

    /// <summary>Failure emitted by the inner callback.</summary>
    private const string InnerFailure = "inner failure";

    /// <summary>A failed inner save retains its provider error through the parent restore.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedProviderFailurePreservesCause()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var failure = new System.Data.DataException(InnerFailure);
        var operation = database.TransactionAsync(
            (session, token) => session.SavepointAsync(
                (outer, childToken) =>
                {
                    connection.LastTransaction!.SaveFailure = failure;
                    return outer.SavepointAsync(static (_, _) => Task.CompletedTask, childToken);
                },
                token),
            CancellationToken.None);
        var error = await Assert.That(async () => await operation).Throws<System.Data.DataException>();
        await Assert.That(error).IsSameReferenceAs(failure);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
    }

    /// <summary>Nested and sibling scopes receive unique names and release in ownership order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedSuccess_UsesDistinctNamesAndReleasesInOrder()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            static async (session, token) => await session.SavepointAsync(
                static async (outer, childToken) =>
                {
                    await outer.SavepointAsync(static (_, _) => Task.CompletedTask, childToken);
                    await outer.SavepointAsync(static (_, _) => Task.CompletedTask, childToken);
                }, token), CancellationToken.None);

        var events = SavepointEvents(connection);
        const int expectedCount = 6;
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const int fifth = 5;
        await Assert.That(events.Count).IsEqualTo(expectedCount);
        await Assert.That(events[0]).StartsWith(Save);
        await Assert.That(events[1]).StartsWith(Save);
        await Assert.That(events[third]).StartsWith(Save);
        var outerName = events[0][Save.Length..];
        var firstName = events[1][Save.Length..];
        var secondName = events[third][Save.Length..];
        await Assert.That(outerName.Length).IsGreaterThan(0);
        await Assert.That(firstName).IsNotEqualTo(outerName);
        await Assert.That(secondName).IsNotEqualTo(outerName);
        await Assert.That(secondName).IsNotEqualTo(firstName);
        await Assert.That(events[second]).IsEqualTo(Release + firstName);
        await Assert.That(events[fourth]).IsEqualTo(Release + secondName);
        await Assert.That(events[fifth]).IsEqualTo(Release + outerName);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Catching an inner failure restores and releases it while the outer scope remains usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InnerFailure_RestoresThenReleasesAndOuterContinues()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) => await session.SavepointAsync(
                async (outer, childToken) =>
                {
                    var error = await Assert.That(async () => await outer.SavepointAsync(
                        static (_, _) => Task.FromException(new InvalidOperationException(InnerFailure)),
                        childToken)).Throws<InvalidOperationException>();
                    await Assert.That(error!.Message).IsEqualTo(InnerFailure);
                    _ = await outer.ExecuteAsync(static command => command.CommandText = "after inner", null, childToken);
                }, token), CancellationToken.None);

        var events = SavepointEvents(connection);
        const int expectedCount = 5;
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        await Assert.That(events.Count).IsEqualTo(expectedCount);
        await Assert.That(events[0]).StartsWith(Save);
        await Assert.That(events[1]).StartsWith(Save);
        var outerName = events[0][Save.Length..];
        var innerName = events[1][Save.Length..];
        await Assert.That(innerName).IsNotEqualTo(outerName);
        await Assert.That(events[second]).IsEqualTo(Restore + innerName);
        await Assert.That(events[third]).IsEqualTo(Release + innerName);
        await Assert.That(events[fourth]).IsEqualTo(Release + outerName);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>The parent session rejects commands and further scopes while its child owns the transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParentWhileChildActive_RejectsConcurrentOperations()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) => await session.SavepointAsync(
                async (child, childToken) =>
                {
                    await Assert.That(async () => await session.ExecuteAsync(static command => command.CommandText = "parent", null, childToken))
                        .Throws<InvalidOperationException>();
                    await Assert.That(async () => await session.SavepointAsync(static (_, _) => Task.CompletedTask, childToken))
                        .Throws<InvalidOperationException>();
                    _ = await child.ExecuteAsync(static command => command.CommandText = "child", null, childToken);
                }, token), CancellationToken.None);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].CommandText).IsEqualTo("child");
        var events = SavepointEvents(connection);
        const int expectedEvents = 2;
        await Assert.That(events.Count).IsEqualTo(expectedEvents);
        await Assert.That(events[0]).StartsWith(Save);
        await Assert.That(events[1]).IsEqualTo(Release + events[0][Save.Length..]);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Collects provider savepoint events without unrelated transaction or command events.</summary>
    /// <param name="connection">Recording provider.</param>
    /// <returns>Ordered savepoint lifecycle events.</returns>
    private static List<string> SavepointEvents(RecordingConnection connection)
    {
        List<string> result = [];
        foreach (var item in connection.Events)
        {
            if (item.StartsWith(Save, StringComparison.Ordinal) || item.StartsWith(Release, StringComparison.Ordinal)
                || item.StartsWith(Restore, StringComparison.Ordinal))
            {
                result.Add(item);
            }
        }

        return result;
    }
}
