// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks session busy guards during returning-batch receive callbacks.</summary>
public sealed class RelationalReturningReentryTests
{
    /// <summary>Rejects reentrant commands without poisoning the session after the batch.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReceiveCallbackCannotReenterSession()
    {
        using var table = new DataTable();
        _ = table.Columns.Add("id", typeof(int));
        _ = table.Rows.Add(1);
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        var rejected = new List<Task<int>>();
        var received = 0;
        await database.TransactionAsync(
            async (session, token) =>
            {
                int[] input = [1];
                var executed = await session.ExecuteReturningBatchAsync(
                    static command => command.CommandText = "INSERT INTO items DEFAULT VALUES RETURNING id",
                    input.ToAsyncEnumerable(),
                    static (_, _) => { },
                    (_, _) =>
                    {
                        received++;
                        rejected.Add(session.ExecuteAsync(static command => command.CommandText = "reentrant command", null, token));
                    },
                    token);
                await Assert.That(executed).IsEqualTo(1L);
                await Assert.That(rejected.Count).IsEqualTo(1);
                await Assert.That(async () => await rejected[0]).Throws<InvalidOperationException>();
                var affected = await session.ExecuteAsync(static command => command.CommandText = "after returning", null, token);
                await Assert.That(affected).IsEqualTo(1);
            },
            CancellationToken.None);
        await Assert.That(received).IsEqualTo(1);
        const int commandCount = 2;
        await Assert.That(connection.Commands.Count).IsEqualTo(commandCount);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[1].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
