// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks projected queries within a relational transaction.</summary>
public sealed class RelationalSessionProjectionTests
{
    /// <summary>Provider command text used by the fixture.</summary>
    private const string Query = "query";

    /// <summary>Parameter name used by the fixture.</summary>
    private const string Parameter = "@value";

    /// <summary>First fixture value.</summary>
    private const string First = "first";

    /// <summary>Parameter value used by the fixture.</summary>
    private const int ParameterValue = 42;

    /// <summary>Number of rows and the second row's value.</summary>
    private const int RowCount = 2;

    /// <summary>Projects records while preserving parameters, transaction ownership and database nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionUsesTransactionAndParameters()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var values = await session.QueryAsync(
                    static command => command.CommandText = Query,
                    new Dictionary<string, object?> { [Parameter] = ParameterValue, ["@null"] = null },
                    static record => (record.GetString(0), record.IsDBNull(1) ? (int?)null : record.GetInt32(1)),
                    token).ToArrayAsync(token);
                await Assert.That(values.Length).IsEqualTo(RowCount);
                await Assert.That(values[0]).IsEqualTo((First, (int?)null));
                await Assert.That(values[1]).IsEqualTo(("second", (int?)RowCount));
                await Assert.That(connection.Commands[0].Transaction).IsSameReferenceAs(connection.LastTransaction);
                await Assert.That(connection.Commands[0].Parameters[Parameter].Value).IsEqualTo(ParameterValue);
                await Assert.That(connection.Commands[0].Parameters["@null"].Value).IsSameReferenceAs(DBNull.Value);
                await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
                await Assert.That(connection.Commands[0].Disposed).IsTrue();
            }, CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Rejects missing delegates and a canceled enumeration without occupying the session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DelegateAndCancellationGuards()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                await Assert.That(() => session.QueryAsync(null!, null, static row => row.GetString(0), token)).Throws<ArgumentNullException>();
                await Assert.That(() => session.QueryAsync<string>(static command => command.CommandText = Query, null, null!, token)).Throws<ArgumentNullException>();
                using var canceled = new CancellationTokenSource();
                await canceled.CancelAsync();
                await Assert.That(async () => await session.QueryAsync(
                    static command => command.CommandText = Query,
                    null,
                    static row => row.GetString(0),
                    canceled.Token).ToArrayAsync()).Throws<OperationCanceledException>();
                await Assert.That(connection.Commands.Count).IsEqualTo(0);
                _ = await session.ExecuteAsync(static command => command.CommandText = Query, null, token);
            }, CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Early disposal closes the reader and releases the session for another operation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalReleasesSession()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                await using var iterator = session.QueryAsync(
                    static command => command.CommandText = Query,
                    null,
                    static row => row.GetString(0),
                    token).GetAsyncEnumerator(token);
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
                await Assert.That(iterator.Current).IsEqualTo(First);
                await Assert.That(() => session.ExecuteAsync(static command => command.CommandText = Query, null, token)).Throws<InvalidOperationException>();
                await iterator.DisposeAsync();
                await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
                await Assert.That(connection.Commands[0].Disposed).IsTrue();
                _ = await session.ExecuteAsync(static command => command.CommandText = Query, null, token);
            }, CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Enumerator cancellation between rows closes the reader and releases the operation slot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EnumerationCancellationReleasesSession()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await database.TransactionAsync(
            async (session, token) =>
            {
                using var cancellation = new CancellationTokenSource();
                await using var iterator = session.QueryAsync(
                    static command => command.CommandText = Query,
                    null,
                    static row => row.GetString(0),
                    token).GetAsyncEnumerator(cancellation.Token);
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
                await cancellation.CancelAsync();
                await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
                await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
                await Assert.That(connection.Commands[0].Disposed).IsTrue();
                _ = await session.ExecuteAsync(static command => command.CommandText = Query, null, token);
            }, CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>A query left active causes rollback and cannot continue after its transaction ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EscapedEnumeratorExpires()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        IAsyncEnumerator<string>? iterator = null;
        await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
            {
                iterator = session.QueryAsync(static command => command.CommandText = Query, null, static row => row.GetString(0), token).GetAsyncEnumerator(token);
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            }, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        try
        {
            await Assert.That(async () => await iterator!.MoveNextAsync()).Throws<InvalidOperationException>();
        }
        finally
        {
            await iterator!.DisposeAsync();
        }

        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>A projected stream first enumerated after commit cannot start a command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeferredStreamExpires()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        IAsyncEnumerable<string>? stream = null;
        await database.TransactionAsync(
            (session, token) =>
            {
                stream = session.QueryAsync(static command => command.CommandText = Query, null, static row => row.GetString(0), token);
                return Task.CompletedTask;
            }, CancellationToken.None);
        await Assert.That(async () => await stream!.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
    }

    /// <summary>Projection failures propagate, clean up the reader and roll back the transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionFailureRollsBack()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        var failure = new DataException("projection failed");
        var thrown = await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
            {
                _ = await session.QueryAsync<string>(static command => command.CommandText = Query, null, _ => throw failure, token).ToArrayAsync(token);
            }, CancellationToken.None)).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Provider failures dispose the command and roll back the transaction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProviderFailureRollsBack()
    {
        var failure = new DataException("provider failed");
        var connection = CreateRows();
        connection.ExecuteFailure = failure;
        var database = new RelationalDatabase(() => connection);
        var thrown = await Assert.That(() => database.TransactionAsync(
            static async (session, token) =>
            {
                _ = await session.QueryAsync(static command => command.CommandText = Query, null, static row => row.GetString(0), token).ToArrayAsync(token);
            }, CancellationToken.None)).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
    }

    /// <summary>Creates a reader with two records and a database null.</summary>
    /// <returns>Recording connection containing the rows.</returns>
    private static RecordingConnection CreateRows()
    {
        var table = new DataTable();
        _ = table.Columns.Add("name", typeof(string));
        _ = table.Columns.Add("value", typeof(int));
        _ = table.Rows.Add(First, DBNull.Value);
        _ = table.Rows.Add("second", RowCount);
        return new RecordingConnection { Results = table };
    }
}
