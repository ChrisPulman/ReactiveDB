// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks successful relational savepoint sessions and their lifetimes.</summary>
public sealed class RelationalSavepointTests
{
    /// <summary>Prefix for a provider savepoint creation event.</summary>
    private const string Save = "Save:";

    /// <summary>Prefix for a provider savepoint release event.</summary>
    private const string Release = "Release:";

    /// <summary>Command rejected after the child expires.</summary>
    private const string Expired = "expired";

    /// <summary>Value exposed by the recording provider.</summary>
    private const int Result = 7;

    /// <summary>A child shares the transaction, expires on release, and leaves its parent reusable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuccessfulChildReleasesAndParentCommits()
    {
        var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(Result);
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        RelationalSession? child = null;
        await database.TransactionAsync(
            async (session, token) =>
            {
                _ = await session.ExecuteAsync(static command => command.CommandText = "before", null, token);
                await session.SavepointAsync(
                    async (scope, innerToken) =>
                    {
                        child = scope;
                        _ = await scope.ExecuteAsync(static command => command.CommandText = "child write", null, innerToken);
                        var values = await scope.QueryAsync(static command => command.CommandText = "child query", null, static row => row.GetInt32(0), innerToken).ToArrayAsync(innerToken);
                        await Assert.That(values.Length).IsEqualTo(1);
                        await Assert.That(values[0]).IsEqualTo(Result);
                    }, token);
                await Assert.That(connection.LastTransaction!.Committed).IsFalse();
                await Assert.That(() => child!.ExecuteAsync(static command => command.CommandText = Expired, null, token)).Throws<InvalidOperationException>();
                _ = await session.ExecuteAsync(static command => command.CommandText = "after", null, token);
                await session.SavepointAsync(
                    static async (scope, innerToken) => _ = await scope.ExecuteAsync(static command => command.CommandText = "second child", null, innerToken),
                    token);
            }, CancellationToken.None);

        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        foreach (var command in connection.Commands)
        {
            await Assert.That(command.Transaction).IsSameReferenceAs(connection.LastTransaction);
            await Assert.That(command.Disposed).IsTrue();
        }

        await AssertEventsAsync(connection);
        await Assert.That(() => child!.ExecuteAsync(static command => command.CommandText = Expired, null, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks distinct savepoint identities and ordering relative to commit.</summary>
    /// <param name="connection">Recording provider connection.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertEventsAsync(RecordingConnection connection)
    {
        var firstSave = connection.Events.FindIndex(static value => value.StartsWith(Save, StringComparison.Ordinal));
        await Assert.That(firstSave >= 0).IsTrue();
        var firstName = connection.Events[firstSave][Save.Length..];
        await Assert.That(firstName.Length > 0).IsTrue();
        var firstRelease = connection.Events.IndexOf(Release + firstName);
        await Assert.That(firstRelease > firstSave).IsTrue();
        var secondSave = connection.Events.FindIndex(firstRelease + 1, static value => value.StartsWith(Save, StringComparison.Ordinal));
        await Assert.That(secondSave > firstRelease).IsTrue();
        var secondName = connection.Events[secondSave][Save.Length..];
        await Assert.That(secondName).IsNotEqualTo(firstName);
        var secondRelease = connection.Events.IndexOf(Release + secondName);
        await Assert.That(secondRelease > secondSave).IsTrue();
        await Assert.That(connection.Events.IndexOf("Commit") > secondRelease).IsTrue();
        await Assert.That(connection.Events.FindIndex(static value => value.StartsWith("Restore:", StringComparison.Ordinal))).IsEqualTo(-1);
    }
}
