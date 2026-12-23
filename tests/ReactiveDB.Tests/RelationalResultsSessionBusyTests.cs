// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks session exclusivity while a multiple-result reader is active.</summary>
public sealed class RelationalResultsSessionBusyTests
{
    /// <summary>Rejects overlapping operations and releases the session after early disposal.</summary>
    /// <param name="projected">Whether to use the typed result overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ActiveReaderBlocksOperationsUntilDisposed(bool projected)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                if (projected)
                {
                    var sequence = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, static (_, row) => row.GetInt32(0), token);
                    await CheckAsync(session, connection, sequence.GetAsyncEnumerator(token), token);
                }
                else
                {
                    var sequence = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token);
                    await CheckAsync(session, connection, sequence.GetAsyncEnumerator(token), token);
                }
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Tests overlap and recovery for either result representation.</summary>
    /// <typeparam name="T">Result payload type.</typeparam>
    /// <param name="session">Transaction session.</param>
    /// <param name="connection">Recording provider connection.</param>
    /// <param name="cursor">Multiple-result enumerator.</param>
    /// <param name="token">Transaction cancellation token.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync<T>(
        RelationalSession session,
        RecordingConnection connection,
        IAsyncEnumerator<RelationalResult<T>> cursor,
        CancellationToken token)
    {
        await using (cursor)
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.ResultIndex).IsEqualTo(0);
            await Assert.That(cursor.Current.RowIndex).IsEqualTo(0L);
            await Assert.That(() => session.ExecuteAsync(RelationalResultsFixture.Configure, null, token)).Throws<InvalidOperationException>();
            await using (var overlap = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).GetAsyncEnumerator(token))
            {
                await Assert.That(async () => await overlap.MoveNextAsync()).Throws<InvalidOperationException>();
            }

            await Assert.That(connection.Commands.Count).IsEqualTo(1);
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.ResultIndex).IsEqualTo(0);
            await Assert.That(cursor.Current.RowIndex).IsEqualTo(1L);
        }

        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        _ = await session.ExecuteAsync(RelationalResultsFixture.Configure, null, token);
        await using var next = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).GetAsyncEnumerator(token);
        await Assert.That(await next.MoveNextAsync()).IsTrue();
        await Assert.That(next.Current.ResultIndex).IsEqualTo(0);
    }
}
