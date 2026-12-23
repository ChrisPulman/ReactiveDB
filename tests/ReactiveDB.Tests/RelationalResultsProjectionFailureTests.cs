// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks projected failures and cancellation in a later result set.</summary>
public sealed class RelationalResultsProjectionFailureTests
{
    /// <summary>Zero-based index of the nonempty result after an empty set.</summary>
    private const int LaterSet = 2;

    /// <summary>First value in the fixture.</summary>
    private const int FirstValue = 10;

    /// <summary>Second value in the fixture.</summary>
    private const int SecondValue = 20;

    /// <summary>Database-level projection failure or cancellation closes its owned resources.</summary>
    /// <param name="cancel">Whether the later projection cancels instead of throwing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DatabaseProjectionStopsInLaterSet(bool cancel)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var failure = new DataException("later projection");
        using var cancellation = new CancellationTokenSource();
        var seen = new List<int>();
        var stream = database.QueryMultipleAsync(
            RelationalResultsFixture.Configure,
            null,
            (index, record) => Project(index, record, seen, cancellation, failure, cancel),
            cancellation.Token);
        await using var cursor = stream.GetAsyncEnumerator(cancellation.Token);
        await CheckFirstRowsAsync(cursor);
        if (cancel)
        {
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }
        else
        {
            var error = await Assert.That(async () => await cursor.MoveNextAsync()).Throws<DataException>();
            await Assert.That(error).IsSameReferenceAs(failure);
        }

        await CheckProjectionCallsAsync(seen);
        await CheckResourcesAsync(connection);
    }

    /// <summary>An uncaught later projection failure or cancellation rolls back its transaction.</summary>
    /// <param name="cancel">Whether the later projection cancels instead of throwing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransactionProjectionRollsBack(bool cancel)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        var failure = new DataException("later projection");
        using var cancellation = new CancellationTokenSource();
        var seen = new List<int>();
        Task RunAsync() => database.TransactionAsync(
            async (session, token) =>
            {
                var stream = session.QueryMultipleAsync(
                    RelationalResultsFixture.Configure,
                    null,
                    (index, record) => Project(index, record, seen, cancellation, failure, cancel),
                    token);
                await using var cursor = stream.GetAsyncEnumerator(token);
                await CheckFirstRowsAsync(cursor);
                _ = await cursor.MoveNextAsync();
            }, cancellation.Token);

        if (cancel)
        {
            await Assert.That(async () => await RunAsync()).Throws<OperationCanceledException>();
        }
        else
        {
            var error = await Assert.That(async () => await RunAsync()).Throws<DataException>();
            await Assert.That(error).IsSameReferenceAs(failure);
        }

        await CheckProjectionCallsAsync(seen);
        await CheckResourcesAsync(connection);
        await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken).IsEqualTo(CancellationToken.None);
    }

    /// <summary>Projects the first set, then fails or cancels while projecting the later set.</summary>
    /// <param name="index">Zero-based result-set index.</param>
    /// <param name="record">Current provider record.</param>
    /// <param name="seen">Observed projection calls.</param>
    /// <param name="cancellation">Operation cancellation source.</param>
    /// <param name="failure">Exception used by the failure scenario.</param>
    /// <param name="cancel">Whether to cancel rather than throw.</param>
    /// <returns>The projected value.</returns>
    private static int Project(int index, IDataRecord record, List<int> seen, CancellationTokenSource cancellation, DataException failure, bool cancel)
    {
        seen.Add(index);
        if (index != LaterSet)
        {
            return record.GetInt32(0);
        }

        if (!cancel)
        {
            throw failure;
        }

        cancellation.Cancel();
        return record.GetString(0).Length;
    }

    /// <summary>Confirms two first-set rows are delivered before entering the later set.</summary>
    /// <param name="cursor">Result enumerator.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckFirstRowsAsync(IAsyncEnumerator<RelationalResult<int>> cursor)
    {
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current).IsEqualTo(new(0, 0, FirstValue));
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current).IsEqualTo(new(0, 1, SecondValue));
    }

    /// <summary>Checks the empty set advances the set index without invoking the projection.</summary>
    /// <param name="seen">Result-set indices passed to the projection.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckProjectionCallsAsync(List<int> seen)
    {
        int[] expected = [0, 0, LaterSet];
        await Assert.That(seen).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Checks provider reader, command and connection were disposed.</summary>
    /// <param name="connection">Owned recording connection.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckResourcesAsync(RecordingConnection connection)
    {
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
