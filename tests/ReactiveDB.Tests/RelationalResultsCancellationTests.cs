// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation of database-level multiple-result queries.</summary>
public sealed class RelationalResultsCancellationTests
{
    /// <summary>Combines distinct operation and enumeration tokens for owned and scoped readers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctTokens()
    {
        const int expectedRows = 4;
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var database = new RelationalDatabase(RelationalResultsFixture.Create);
        var dictionaries = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, operation.Token);
        var projected = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, static (_, row) => row.FieldCount, operation.Token);
        await Assert.That(await dictionaries.CountAsync(enumeration.Token)).IsEqualTo(expectedRows);
        await Assert.That(await projected.CountAsync(enumeration.Token)).IsEqualTo(expectedRows);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var scoped = session.QueryMultipleAsync(RelationalResultsFixture.Configure, null, token);
                await Assert.That(await scoped.CountAsync(enumeration.Token)).IsEqualTo(expectedRows);
            },
            operation.Token);
    }

    /// <summary>A canceled operation or enumeration token prevents connection acquisition.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <param name="operation">Whether the operation token is canceled instead of the enumerator token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task PreCanceled_DoesNotOpenConnection(bool projected, bool operation)
    {
        var connection = RelationalResultsFixture.Create();
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return connection;
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var operationToken = operation ? cancellation.Token : CancellationToken.None;
        var enumerationToken = operation ? CancellationToken.None : cancellation.Token;
        if (projected)
        {
            var query = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, static (_, row) => row.GetValue(0), operationToken);
            await PreCanceledAsync(query, enumerationToken);
        }
        else
        {
            var query = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, operationToken);
            await PreCanceledAsync(query, enumerationToken);
        }

        await Assert.That(acquired).IsFalse();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        connection.Dispose();
    }

    /// <summary>Cancellation between rows disposes the reader, command and owned connection.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <param name="operation">Whether to cancel the operation token instead of the enumerator token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CancellationBetweenRows_ReleasesResources(bool projected, bool operation)
    {
        var connection = RelationalResultsFixture.Create();
        var database = new RelationalDatabase(() => connection);
        using var cancellation = new CancellationTokenSource();
        var operationToken = operation ? cancellation.Token : CancellationToken.None;
        var enumerationToken = operation ? CancellationToken.None : cancellation.Token;
        if (projected)
        {
            var query = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, static (_, row) => row.GetValue(0), operationToken);
            await BetweenRowsAsync(query, cancellation, enumerationToken);
        }
        else
        {
            var query = database.QueryMultipleAsync(RelationalResultsFixture.Configure, null, operationToken);
            await BetweenRowsAsync(query, cancellation, enumerationToken);
        }

        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Confirms a canceled query fails on its first move.</summary>
    /// <typeparam name="T">Result value type.</typeparam>
    /// <param name="query">Query under test.</param>
    /// <param name="token">Enumerator cancellation.</param>
    /// <returns>Test completion.</returns>
    private static async Task PreCanceledAsync<T>(IAsyncEnumerable<RelationalResult<T>> query, CancellationToken token)
    {
        await using var cursor = query.GetAsyncEnumerator(token);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Cancels after the first row and checks the next move.</summary>
    /// <typeparam name="T">Result value type.</typeparam>
    /// <param name="query">Query under test.</param>
    /// <param name="cancellation">Selected token source.</param>
    /// <param name="token">Enumerator cancellation.</param>
    /// <returns>Test completion.</returns>
    private static async Task BetweenRowsAsync<T>(IAsyncEnumerable<RelationalResult<T>> query, CancellationTokenSource cancellation, CancellationToken token)
    {
        await using var cursor = query.GetAsyncEnumerator(token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current.ResultIndex).IsEqualTo(0);
        await Assert.That(cursor.Current.RowIndex).IsEqualTo(0L);
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }
}
