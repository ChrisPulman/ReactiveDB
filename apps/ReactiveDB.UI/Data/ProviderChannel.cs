// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Runs scripts on one connection, so that temporary tables, session settings and open transactions last from one script to the next.</summary>
/// <param name="dialect">Adapter.</param>
/// <param name="text">Connection string.</param>
/// <param name="isDedicated">Whether the connection is really closed at the end instead of returning to a pool.</param>
/// <param name="isReadOnly">Whether changes are refused.</param>
internal sealed class ProviderChannel(ProviderDialect dialect, string text, bool isDedicated, bool isReadOnly) : IQueryChannel
{
    /// <summary>Ends a running script when the channel is disposed.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Connection, or null before the first script.</summary>
    private ProviderConnection? _connection;

    /// <summary>One while a script runs, and after the connection was closed.</summary>
    private int _busy;

    /// <summary>Row limit that a MySQL server applies, or zero.</summary>
    private long _serverLimit;

    /// <summary>Database of the new connection.</summary>
    private string _database = string.Empty;

    /// <summary>Whether any script so far could have opened a transaction, now or for later statements.</summary>
    private bool _usesTransactions;

    /// <inheritdoc/>
    public bool InTransaction { get; private set; }

    /// <inheritdoc/>
    public string? OtherDatabase { get; private set; }

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_closing.IsCancellationRequested, this);
        if (isReadOnly)
        {
            ReadOnlyScript.Check(dialect, sql);
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            throw new InvalidOperationException("Another script is still running here. Wait until it finishes, or cancel it.");
        }

        _usesTransactions = _usesTransactions || ProviderScript.MentionsTransaction(sql);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
        try
        {
            foreach (var unit in ProviderScript.Split(dialect, sql))
            {
                for (var run = 0; run < unit.Repeat; run++)
                {
                    var connection = await ConnectAsync(stopping.Token).ConfigureAwait(false);
                    await foreach (var outcome in RunAsync(connection, unit, options, stopping.Token).ConfigureAwait(false))
                    {
                        yield return outcome;
                    }
                }
            }
        }
        finally
        {
            await ReleaseAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_closing.IsCancellationRequested)
        {
            return;
        }

        await _closing.CancelAsync().ConfigureAwait(false);
        await CloseAsync().ConfigureAwait(false);
    }

    /// <summary>Runs one part of a script.</summary>
    /// <param name="connection">Open connection.</param>
    /// <param name="unit">Statements sent at once.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops execution and row reads.</param>
    /// <returns>Each result, and the rows changed by the statements around them.</returns>
    private async IAsyncEnumerable<StatementResult> RunAsync(
        ProviderConnection connection,
        ProviderUnit unit,
        ExecutionOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await LimitAsync(connection, unit, options.RowLimit, cancellationToken).ConfigureAwait(false);
        var hasTransaction = dialect == ProviderDialect.SqlServer ? _usesTransactions : InTransaction;
        var guard = await ProviderGuard.StartAsync(connection, text, unit.IsQuery && hasTransaction, cancellationToken).ConfigureAwait(false);
        await using var protection = guard.ConfigureAwait(false);

        // A SQLite statement makes all its changes before the first row.
        var canStop = dialect == ProviderDialect.Sqlite || unit.IsQuery;
        var outcomes = new ProviderOutcomes(connection, unit, options.RowLimit, canStop);
        var reader = await connection.ReadAsync(unit.Sql, options.Parameters, canStop ? guard.CanStopAsync : null, cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            await foreach (var outcome in outcomes.ReadAsync(reader, cancellationToken).ConfigureAwait(false))
            {
                yield return outcome;
            }
        }

        guard.End(!reader.IsStopped);
        if (outcomes.Rest() is { } rest)
        {
            yield return rest;
        }
    }

    /// <summary>Opens the connection, or replaces it when the server closed it.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The open connection.</returns>
    /// <exception cref="InvalidOperationException">An open transaction was lost.</exception>
    private async ValueTask<ProviderConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        if (_connection is { } current)
        {
            if (await current.AnswersAsync(cancellationToken).ConfigureAwait(false))
            {
                return current;
            }

            cancellationToken.ThrowIfCancellationRequested();
            await current.DisposeAsync().ConfigureAwait(false);
        }

        var isReplaced = _connection is not null;
        _connection = null;
        _serverLimit = 0;
        var connection = await ProviderConnection.OpenAsync(dialect, isDedicated ? ProviderText.Dedicated(text) : text, cancellationToken).ConfigureAwait(false);
        _connection = connection;
        _database = connection.Database;
        if (isReadOnly && dialect == ProviderDialect.MySql)
        {
            _ = await connection.ExecuteAsync("SET SESSION TRANSACTION READ ONLY", null, cancellationToken).ConfigureAwait(false);
        }

        if (InTransaction)
        {
            InTransaction = false;
            throw new InvalidOperationException(
                "The connection to the server was lost, and the server undid the open transaction. This script was not run. "
                + "A new connection is open, so start again from the beginning of the transaction.");
        }

        if (isReplaced)
        {
            connection.Messages.Add("The connection to the server was lost, so a new one was opened. Temporary tables and settings of the old connection are gone.");
        }

        return connection;
    }

    /// <summary>Lets a MySQL server stop at the row limit by itself. The limit applies to queries only, not to rows that a statement stores.</summary>
    /// <param name="connection">Open connection.</param>
    /// <param name="unit">Statements about to run.</param>
    /// <param name="rowLimit">Rows that the caller keeps, or zero for all.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion of the change.</returns>
    private async ValueTask LimitAsync(ProviderConnection connection, ProviderUnit unit, int rowLimit, CancellationToken cancellationToken)
    {
        // A limit would also change the plan that EXPLAIN shows.
        var limit = rowLimit == 0 || unit.IsPlan ? 0 : rowLimit + 1L;
        if (dialect != ProviderDialect.MySql || limit == _serverLimit)
        {
            return;
        }

        _ = await connection.ExecuteAsync($"SET SESSION sql_select_limit = {(limit == 0 ? "DEFAULT" : $"{limit}")}", null, cancellationToken).ConfigureAwait(false);
        _serverLimit = limit;
    }

    /// <summary>Reads the transaction state after a script and makes the channel available again.</summary>
    /// <returns>Completion of the change.</returns>
    private async ValueTask ReleaseAsync()
    {
        if (_connection is { IsOpen: true } connection && (_usesTransactions || dialect == ProviderDialect.Sqlite))
        {
            try
            {
                InTransaction = await connection.InTransactionAsync().ConfigureAwait(false);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException)
            {
                // The next script notices that the connection is lost.
                _ = error;
            }
        }

        // The schema list of the editor shows the choice of MySQL. SQL Server has a database there that no list shows.
        var present = dialect == ProviderDialect.SqlServer && _connection is { IsOpen: true } open ? open.Database : _database;
        OtherDatabase = present == _database ? null : present;

        // Texts of a statement that failed or was stopped must not appear beside the next script.
        _ = _connection?.Messages.Take();
        Volatile.Write(ref _busy, 0);
        if (_closing.IsCancellationRequested)
        {
            await CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Undoes an open transaction and closes the connection, unless a script still runs. That script closes it when it ends.</summary>
    /// <returns>Completion of the close.</returns>
    private async ValueTask CloseAsync()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            return;
        }

        _closing.Dispose();
        if (_connection is not { } connection)
        {
            return;
        }

        if (InTransaction && connection.IsOpen)
        {
            try
            {
                _ = await connection.ExecuteAsync("ROLLBACK", null, CancellationToken.None).ConfigureAwait(false);
            }
            catch (DbException error)
            {
                // Closing the connection has the same effect.
                _ = error;
            }
        }

        InTransaction = false;
        await connection.DisposeAsync().ConfigureAwait(false);
    }
}
