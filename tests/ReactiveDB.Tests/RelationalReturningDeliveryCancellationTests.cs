// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation during provider reader creation prevents first-row delivery and commits.</summary>
public sealed class RelationalReturningDeliveryCancellationTests
{
    /// <summary>One returning command input.</summary>
    private static readonly int[] Rows = [1];

    /// <summary>Cancellation after provider execution but before delivery prevents callbacks on both API surfaces.</summary>
    /// <param name="sessionApi">Whether to invoke the session API within an explicit transaction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProviderCancellationPreventsReceiveAndRollsBack(bool sessionApi)
    {
        using var cancellation = new CancellationTokenSource();
        using var table = new DataTable();
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(1);
        var opened = false;
        var received = false;
        System.Data.Common.DbDataReader OpenReader(RecordingCommand _)
        {
            opened = true;
            var reader = table.CreateDataReader();
            cancellation.Cancel();
            return reader;
        }

        var connection = new RecordingConnection { ReaderFactory = OpenReader };
        var database = new RelationalDatabase(() => connection);
        if (sessionApi)
        {
            await Assert.That(() => database.TransactionAsync(
                (session, token) => session.ExecuteReturningBatchAsync(
                    static command => command.CommandText = "returning",
                    Rows.ToAsyncEnumerable(),
                    static (_, _) => { },
                    (_, _) => received = true,
                    token),
                cancellation.Token)).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(() => database.ExecuteReturningBatchAsync(
                static command => command.CommandText = "returning",
                Rows.ToAsyncEnumerable(),
                static (_, _) => { },
                (_, _) => received = true,
                cancellation.Token)).Throws<OperationCanceledException>();
        }

        await Assert.That(opened).IsTrue();
        await Assert.That(received).IsFalse();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
