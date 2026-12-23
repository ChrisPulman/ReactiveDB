// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks escaped multiple-result streams cannot outlive their transaction session.</summary>
public sealed class RelationalResultsLifetimeTests
{
    /// <summary>An active escaped cursor prevents commit and is invalidated after outer rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ActiveEscapedEnumeratorForcesRollback()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        IAsyncEnumerator<RelationalResult<IReadOnlyDictionary<string, object?>>>? escaped = null;
        try
        {
            await Assert.That(() => database.TransactionAsync(
                async (session, token) =>
                {
                    escaped = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token).GetAsyncEnumerator(token);
                    await Assert.That(await escaped.MoveNextAsync()).IsTrue();
                    await Assert.That(escaped.Current.ResultIndex).IsEqualTo(0);
                    await Assert.That(escaped.Current.RowIndex).IsEqualTo(0L);
                },
                CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
            await Assert.That(connection.LastTransaction.Committed).IsFalse();
            await Assert.That(async () => await escaped!.MoveNextAsync()).Throws<InvalidOperationException>();
            await Assert.That(connection.Commands[0].Disposed).IsTrue();
        }
        finally
        {
            if (escaped is not null)
            {
                await escaped.DisposeAsync();
            }
        }
    }

    /// <summary>A deferred stream captured before rollback cannot open a command after session invalidation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeferredStreamCannotStartAfterRollback()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        IAsyncEnumerable<RelationalResult<IReadOnlyDictionary<string, object?>>>? deferred = null;
        var failure = new InvalidOperationException("callback failed");
        var error = await Assert.That(() => database.TransactionAsync(
            (session, token) =>
            {
                deferred = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token);
                return Task.FromException(failure);
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(ReferenceEquals(error, failure)).IsTrue();
        await Assert.That(async () => await deferred!.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
    }

    /// <summary>Even a successfully committed callback cannot lend its session to a later deferred read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeferredTypedStreamCannotStartAfterCommit()
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        IAsyncEnumerable<RelationalResult<int>>? deferred = null;
        await database.TransactionAsync(
            (session, token) =>
            {
                deferred = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, static (_, record) => record.GetInt32(0), token);
                return Task.CompletedTask;
            },
            CancellationToken.None);
        await Assert.That(async () => await deferred!.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }
}
