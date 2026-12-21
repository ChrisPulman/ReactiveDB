// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks owned provider lifetimes and transaction-scoped relational operations.</summary>
public sealed class RelationalDatabaseTests
{
    /// <summary>Shared fixture text.</summary>
    private const string IntegerParameter = "@a";

    /// <summary>Shared fixture text.</summary>
    private const string NullParameter = "@b";

    /// <summary>Shared fixture text.</summary>
    private const string CallbackFailure = "callback";

    /// <summary>Shared fixture text.</summary>
    private const string CommandSql = "command";

    /// <summary>Shared fixture text.</summary>
    private const string FirstValue = "first";

    /// <summary>Shared fixture text.</summary>
    private const string ExpiredSql = "late";

    /// <summary>Shared fixture text.</summary>
    private const string NameColumn = "name";

    /// <summary>Shared fixture text.</summary>
    private const string FirstSql = "one";

    /// <summary>Shared fixture text.</summary>
    private const string QuerySql = "query";

    /// <summary>Shared fixture text.</summary>
    private const string SecondValue = "second";

    /// <summary>Shared fixture text.</summary>
    private const string UpdateSql = "UPDATE t SET a=@a, b=@b";

    /// <summary>Provider affected row count.</summary>
    private const int AffectedCount = 7;

    /// <summary>Typed parameter value.</summary>
    private const int ParameterValue = 42;

    /// <summary>Independent operation count.</summary>
    private const int ConnectionCount = 2;

    /// <summary>Commands retain SQL and bind typed parameters while disposing owned resources.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommandsOwnConnectionsAndBindParameters()
    {
        var connection = new RecordingConnection { AffectedRows = AffectedCount };
        var database = new RelationalDatabase(() => connection);
        var count = await database.ExecuteAsync(
            static command => command.CommandText = UpdateSql,
            new Dictionary<string, object?> { [IntegerParameter] = ParameterValue, [NullParameter] = null },
            CancellationToken.None);
        await Assert.That(count).IsEqualTo(AffectedCount);
        await Assert.That(connection.Disposed).IsTrue();
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(UpdateSql);
        await Assert.That(command.Parameters[IntegerParameter].Value).IsEqualTo(ParameterValue);
        await Assert.That(command.Parameters[NullParameter].Value).IsSameReferenceAs(DBNull.Value);
        await Assert.That(command.Disposed).IsTrue();
    }

    /// <summary>Every independent command acquires a fresh owned connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentOperationsAcquireFreshConnections()
    {
        var connections = new List<RecordingConnection>();
        var database = new RelationalDatabase(() =>
        {
            var connection = new RecordingConnection();
            connections.Add(connection);
            return connection;
        });
        _ = await database.ExecuteAsync(static command => command.CommandText = FirstValue, null, CancellationToken.None);
        _ = await database.ExecuteAsync(static command => command.CommandText = SecondValue, null, CancellationToken.None);
        await Assert.That(connections.Count).IsEqualTo(ConnectionCount);
        foreach (var connection in connections)
        {
            await Assert.That(connection.Disposed).IsTrue();
        }
    }

    /// <summary>Successful transaction callbacks share their provider transaction and expire their session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransactionCommitsAndExpiresSession()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        await database.TransactionAsync(
            async (session, token) =>
        {
            escaped = session;
            _ = await session.ExecuteAsync(static command => command.CommandText = FirstSql, null, token);
            _ = await session.ExecuteAsync(static command => command.CommandText = "two", null, token);
            },
            CancellationToken.None);
        await Assert.That(connection.LastTransaction!.Committed).IsTrue();
        await Assert.That(connection.LastTransaction.RolledBack).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        foreach (var command in connection.Commands)
        {
            await Assert.That(command.Transaction).IsSameReferenceAs(connection.LastTransaction);
        }

        await Assert.That(() => escaped!.ExecuteAsync(static command => command.CommandText = ExpiredSql, null, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Failed and canceled callbacks roll back with an uncanceled token and expire sessions.</summary>
    /// <param name="cancel">Whether the callback cancels rather than throwing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FailureRollsBack(bool cancel)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        using var source = new CancellationTokenSource();
        RelationalSession? escaped = null;
        var operation = database.TransactionAsync(
            async (session, token) =>
        {
            escaped = session;
            _ = await session.ExecuteAsync(static command => command.CommandText = FirstSql, null, token);
            if (cancel)
            {
                await source.CancelAsync();
                return;
            }

            throw new InvalidOperationException(CallbackFailure);
            },
            source.Token);
        if (cancel)
        {
            await Assert.That(async () => await operation).Throws<OperationCanceledException>();
        }
        else
        {
            await Assert.That(async () => await operation).Throws<InvalidOperationException>();
        }

        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.RollbackToken.CanBeCanceled).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(() => escaped!.ExecuteAsync(static command => command.CommandText = ExpiredSql, null, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Rollback errors are surfaced alongside callback failures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackFailureIsReported()
    {
        var connection = new RecordingConnection { RollbackFailure = new DataException("rollback") };
        var database = new RelationalDatabase(() => connection);
        await Assert.That(() => database.TransactionAsync(static (_, _) => Task.FromException(new InvalidOperationException(CallbackFailure)), CancellationToken.None)).Throws<AggregateException>();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>A commit failure is preserved after rollback and resource cleanup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommitFailureRollsBack()
    {
        var failure = new DataException(CallbackFailure);
        var connection = new RecordingConnection { CommitFailure = failure };
        var database = new RelationalDatabase(() => connection);
        var thrown = await Assert.That(() => database.TransactionAsync(static (_, _) => Task.CompletedTask, CancellationToken.None)).Throws<DataException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.LastTransaction.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Queries detach rows and hold the owned connection until enumeration ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamingRowsAreDetachedAndEarlyDisposalCleansUp()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        await using var iterator = database.QueryAsync(static command => command.CommandText = QuerySql, null, CancellationToken.None).GetAsyncEnumerator(CancellationToken.None);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        var first = iterator.Current;
        await Assert.That(first[NameColumn]).IsEqualTo(FirstValue);
        await Assert.That(first["VALUE"]).IsNull();
        await Assert.That(connection.Disposed).IsFalse();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(first["Name"]).IsEqualTo(FirstValue);
        await iterator.DisposeAsync();
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
    }

    /// <summary>An active query rejects concurrent commands, and an escaped enumerator cannot resume after rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BusyAndEscapedQueryGuards()
    {
        var connection = CreateRows();
        var database = new RelationalDatabase(() => connection);
        IAsyncEnumerator<IReadOnlyDictionary<string, object?>>? iterator = null;
        await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
        {
            iterator = session.QueryAsync(static command => command.CommandText = QuerySql, null, token).GetAsyncEnumerator(token);
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await Assert.That(() => session.ExecuteAsync(static command => command.CommandText = "concurrent", null, token)).Throws<InvalidOperationException>();
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        try
        {
            await Assert.That(async () => await iterator!.MoveNextAsync()).Throws<InvalidOperationException>();
        }
        finally
        {
            await iterator!.DisposeAsync();
        }
    }

    /// <summary>Cancellation before acquisition does not invoke the connection factory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledDoesNotAcquireConnection()
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return new RecordingConnection();
        });
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => database.ExecuteAsync(static command => command.CommandText = CommandSql, null, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>Open and execution failures still dispose their connection.</summary>
    /// <param name="opening">Whether opening fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProviderErrorsDisposeConnection(bool opening)
    {
        var connection = new RecordingConnection();
        if (opening)
        {
            connection.OpenFailure = new DataException("open");
        }
        else
        {
            connection.ExecuteFailure = new DataException("execute");
        }

        var database = new RelationalDatabase(() => connection);
        await Assert.That(() => database.ExecuteAsync(static command => command.CommandText = CommandSql, null, CancellationToken.None)).Throws<DataException>();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Null factory results fail before creating a session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullConnectionFactoryResultIsRejected()
    {
        var database = new RelationalDatabase(static () => null!);
        await Assert.That(() => database.ExecuteAsync(static command => command.CommandText = CommandSql, null, CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Rejects a missing connection factory immediately.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullConnectionFactoryIsRejected() =>
        await Assert.That(static () => new RelationalDatabase(null!)).Throws<ArgumentNullException>();

    /// <summary>Rejects output columns differing only by case and disposes the owned reader and connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateOutputNamesAreRejected()
    {
        var table = new DataTable();
        _ = table.Columns.Add("Name", typeof(string));
        _ = table.Columns.Add("name", typeof(string));
        var connection = new RecordingConnection { Results = table };
        var database = new RelationalDatabase(() => connection);
        await Assert.That(async () => await database.QueryAsync(static command => command.CommandText = QuerySql, null, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidOperationException>();
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>A provider reader failure disposes both its command and connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReaderFailureDisposesOwnedResources()
    {
        var connection = new RecordingConnection { ExecuteFailure = new DataException(CallbackFailure) };
        var database = new RelationalDatabase(() => connection);
        await Assert.That(async () => await database.QueryAsync(static command => command.CommandText = QuerySql, null, CancellationToken.None).ToArrayAsync())
            .Throws<DataException>();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Fully consumed nonempty and empty queries release their provider resources.</summary>
    /// <param name="empty">Whether the reader has no rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompleteQueryDisposesOwnedResources(bool empty)
    {
        var connection = CreateRows();
        if (empty)
        {
            connection.Results.Rows.Clear();
        }

        var database = new RelationalDatabase(() => connection);
        var rows = await database.QueryAsync(static command => command.CommandText = QuerySql, null, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : ConnectionCount);
        await Assert.That(connection.Commands[0].Reader!.IsClosed).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Pre-canceled queries and transactions do not invoke the connection factory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledQueryAndTransactionDoNotAcquireConnection()
    {
        var acquired = false;
        var database = new RelationalDatabase(() =>
        {
            acquired = true;
            return new RecordingConnection();
        });
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(async () => await database.QueryAsync(static command => command.CommandText = QuerySql, null, source.Token).ToArrayAsync())
            .Throws<OperationCanceledException>();
        await Assert.That(() => database.TransactionAsync(static (_, _) => Task.CompletedTask, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(acquired).IsFalse();
    }

    /// <summary>Already-open factory connections are rejected and disposed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpenConnectionFactoryResultIsRejected()
    {
        var connection = new RecordingConnection();
        await connection.OpenAsync(CancellationToken.None);
        var database = new RelationalDatabase(() => connection);
        await Assert.That(() => database.ExecuteAsync(static command => command.CommandText = CommandSql, null, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Returning with a pending nonquery drains it before rollback and expires its session.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EscapedPendingCommandDrainsBeforeRollback()
    {
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new RecordingConnection { PendingCommand = completion.Task };
        var database = new RelationalDatabase(() => connection);
        RelationalSession? escaped = null;
        Task<int>? pending = null;
        var transaction = database.TransactionAsync(
            (session, token) =>
            {
                escaped = session;
                pending = session.ExecuteAsync(static command => command.CommandText = CommandSql, null, token);
                return Task.CompletedTask;
            },
            CancellationToken.None);
        try
        {
            await Assert.That(transaction.IsCompleted).IsFalse();
            await Assert.That(connection.LastTransaction!.RolledBack).IsFalse();
            await Assert.That(connection.Disposed).IsFalse();
        }
        finally
        {
            _ = completion.TrySetResult(AffectedCount);
        }

        await Assert.That(async () => await transaction).Throws<InvalidOperationException>();
        await Assert.That(await pending!).IsEqualTo(AffectedCount);
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.LastTransaction.Committed).IsFalse();
        await Assert.That(connection.Disposed).IsTrue();
        await Assert.That(() => escaped!.ExecuteAsync(static command => command.CommandText = ExpiredSql, null, CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Configuration cannot detach the command from its transaction connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsCommandConnectionReplacement()
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        await Assert.That(() => database.TransactionAsync(
            static (session, token) => session.ExecuteAsync(
                static command =>
                {
                    command.CommandText = CommandSql;
                    command.Connection = null;
                },
                null,
                token),
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(connection.LastTransaction!.RolledBack).IsTrue();
        await Assert.That(connection.Commands[0].Disposed).IsTrue();
    }

    /// <summary>Catalog sources never expose provider credentials or acquire a connection for metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogConnectionStringStaysPrivate()
    {
        await using var source = new RelationalDatabase.CatalogSource(static () => throw new InvalidOperationException());
        await Assert.That(source.ConnectionString).IsEqualTo(string.Empty);
    }

    /// <summary>Exercises independent caller and enumerator cancellation at each reader boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReaderCancellationScopes()
    {
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var database = new RelationalDatabase(CreateRows);
        var rows = await database.QueryAsync(static command => command.CommandText = QuerySql, null, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(rows.Length).IsEqualTo(ConnectionCount);
        var tables = await SqliteLive.TablesAsync(database, "main", operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(tables.Length).IsEqualTo(ConnectionCount);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var entries = await session.QueryAsync(static command => command.CommandText = QuerySql, null, token).ToArrayAsync(enumeration.Token);
                await Assert.That(entries.Length).IsEqualTo(ConnectionCount);
            },
            operation.Token);
        await using var connection = CreateRows();
        await connection.OpenAsync(operation.Token);
        await using var command = connection.CreateCommand();
        var results = await RelationalSession.RowsAsync(command, null, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(results.Length).IsEqualTo(ConnectionCount);
    }

    /// <summary>Exercises projected reads with independent caller and enumerator cancellation at each reader boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectedCancellationScopes()
    {
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var database = new RelationalDatabase(CreateRows);
        var rows = await database.QueryAsync(static command => command.CommandText = QuerySql, null, static row => row.FieldCount, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(rows.Length).IsEqualTo(ConnectionCount);
        var tables = await SqliteLive.ReadTableAsync(database, QuerySql, "main", static row => row.FieldCount, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(tables.Length).IsEqualTo(ConnectionCount);
        await database.TransactionAsync(
            async (session, token) =>
            {
                var entries = await session.QueryAsync(static command => command.CommandText = QuerySql, null, static row => row.FieldCount, token).ToArrayAsync(enumeration.Token);
                await Assert.That(entries.Length).IsEqualTo(ConnectionCount);
            },
            operation.Token);
        await using var connection = CreateRows();
        await connection.OpenAsync(operation.Token);
        await using var command = connection.CreateCommand();
        var results = await RelationalSession.RowsAsync(command, null, static row => row.FieldCount, operation.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(results.Length).IsEqualTo(ConnectionCount);
    }

    /// <summary>Creates a two-row reader fixture including a database null.</summary>
    /// <returns>Recording provider connection.</returns>
    private static RecordingConnection CreateRows()
    {
        var table = new DataTable();
        _ = table.Columns.Add("Name", typeof(string));
        _ = table.Columns.Add("Value", typeof(int));
        _ = table.Rows.Add(FirstValue, DBNull.Value);
        _ = table.Rows.Add(SecondValue, ConnectionCount);
        return new RecordingConnection { Results = table };
    }
}
