// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation, failure and transaction closure during provider result transitions.</summary>
public sealed class RelationalResultsTransitionTests
{
    /// <summary>Fixed provider command.</summary>
    private const string CommandTextValue = "results";

    /// <summary>Bound on asynchronous provider coordination.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>Checks cancellation even when the provider ignores its token and reports another result or EOF.</summary>
    /// <param name="typed">Whether to use a typed projection.</param>
    /// <param name="anotherResult">Whether the transition reports a following result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task IgnoredCancellationIsObservedAfterTransition(bool typed, bool anotherResult)
    {
        using var cancellation = new CancellationTokenSource();
        var reader = new RelationalResultsTransitionReader();
        var connection = new RecordingConnection { ReaderFactory = _ => reader };
        var database = new RelationalDatabase(() => connection);
        var (advance, resource) = Cursor(database, typed, cancellation.Token);
        await using (resource)
        {
            await Assert.That(await advance()).IsTrue();
            await Assert.That(reader.Entered.Task.IsCompleted).IsFalse();
            var pending = advance().AsTask();
            await reader.Entered.Task.WaitAsync(Timeout);
            await Assert.That(pending.IsCompleted).IsFalse();
            await cancellation.CancelAsync();
            _ = reader.Completion.TrySetResult(anotherResult);
            await Assert.That(async () => await pending.WaitAsync(Timeout)).Throws<OperationCanceledException>();
        }

        await Assert.That(reader.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Checks that a delayed provider transition failure closes every owned resource.</summary>
    /// <param name="typed">Whether to use a typed projection.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FailedTransitionDisposesReaderCommandAndConnection(bool typed)
    {
        var reader = new RelationalResultsTransitionReader();
        var connection = new RecordingConnection { ReaderFactory = _ => reader };
        var database = new RelationalDatabase(() => connection);
        var (advance, resource) = Cursor(database, typed, CancellationToken.None);
        await using (resource)
        {
            await Assert.That(await advance()).IsTrue();
            var pending = advance().AsTask();
            await reader.Entered.Task.WaitAsync(Timeout);
            _ = reader.Completion.TrySetException(new IOException("Provider transition failed."));
            await Assert.That(async () => await pending.WaitAsync(Timeout)).Throws<IOException>();
        }

        await Assert.That(reader.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Checks that transaction scope closure drains a pending transition before rollback.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ScopeClosureDuringTransitionRejectsFurtherResults()
    {
        var reader = new RelationalResultsTransitionReader();
        var connection = new RecordingConnection { ReaderFactory = _ => reader };
        var database = new RelationalDatabase(() => connection);
        IAsyncDisposable? cursor = null;
        Task<bool>? pending = null;
        var transaction = database.TransactionAsync(
            async (session, token) =>
            {
                var iterator = session.QueryMultipleAsync(
                    static command => command.CommandText = CommandTextValue,
                    null,
                    static (_, row) => row.GetInt32(0),
                    token).GetAsyncEnumerator(token);
                cursor = iterator;
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
                pending = iterator.MoveNextAsync().AsTask();
                await reader.Entered.Task.WaitAsync(Timeout, token);
            },
            CancellationToken.None);
        await reader.Entered.Task.WaitAsync(Timeout);
        await Assert.That(transaction.IsCompleted).IsFalse();
        _ = reader.Completion.TrySetResult(true);
        await Assert.That(async () => await pending!.WaitAsync(Timeout)).Throws<InvalidOperationException>();
        await Assert.That(async () => await transaction.WaitAsync(Timeout)).Throws<InvalidOperationException>();
        await cursor!.DisposeAsync();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(reader.Disposed).IsTrue();
    }

    /// <summary>Creates equivalent typed or dictionary cursors without advancing either result stream.</summary>
    /// <param name="database">Provider-backed database.</param>
    /// <param name="typed">Whether to project typed values.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>The cursor advance operation and disposable owner.</returns>
    private static (Func<ValueTask<bool>> Advance, IAsyncDisposable Resource) Cursor(RelationalDatabase database, bool typed, CancellationToken token)
    {
        if (typed)
        {
            var cursor = database.QueryMultipleAsync(
                static command => command.CommandText = CommandTextValue,
                null,
                static (_, row) => row.GetInt32(0),
                token).GetAsyncEnumerator(token);
            return (cursor.MoveNextAsync, cursor);
        }

        var dictionary = database.QueryMultipleAsync(static command => command.CommandText = CommandTextValue, null, token).GetAsyncEnumerator(token);
        return (dictionary.MoveNextAsync, dictionary);
    }
}
