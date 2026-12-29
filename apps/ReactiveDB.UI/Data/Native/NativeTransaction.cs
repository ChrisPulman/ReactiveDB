// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A transaction that stays open between scripts until the user ends it. It holds the turn to write.</summary>
internal sealed class NativeTransaction
{
    /// <summary>Statement that undoes a transaction.</summary>
    private const string Undo = "ROLLBACK";

    /// <summary>Turn to write.</summary>
    private readonly IDisposable _turn;

    /// <summary>Receives the staged database when the transaction has started.</summary>
    private readonly TaskCompletionSource<DatabaseTransaction> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Receives whether the changes are kept.</summary>
    private readonly TaskCompletionSource<bool> _ending = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The running write, which waits for the end of the transaction.</summary>
    private readonly Task<long> _writing;

    /// <summary>Editor-owned transaction, or null when staging directly in an attached database.</summary>
    private readonly DatabaseConnection? _connection;

    /// <summary>Whether the script that started the transaction is over.</summary>
    private volatile bool _isWaiting;

    /// <summary>Initializes a new instance of the <see cref="NativeTransaction"/> class.</summary>
    /// <param name="store">Database to change.</param>
    /// <param name="turn">Turn to write.</param>
    /// <param name="connection">Editor connection, or null for direct staging.</param>
    private NativeTransaction(NativeStore store, IDisposable turn, DatabaseConnection? connection)
    {
        _turn = turn;
        _connection = connection;
        _writing = connection is null ? store.CommitAsync(StageAsync, CancellationToken.None).AsTask() : Task.FromResult(0L);
        Store = store;
    }

    /// <summary>Gets a value indicating whether the transaction can still be used.</summary>
    internal bool IsOpen => !_ending.Task.IsCompleted;

    /// <summary>Gets or sets a value indicating whether only the user can end the transaction, because the script that started it is over.</summary>
    internal bool IsWaiting
    {
        get => _isWaiting;
        set => _isWaiting = value;
    }

    /// <summary>Gets the database that changes.</summary>
    internal NativeStore Store { get; }

    /// <summary>Gets the staged database, which sees the changes made so far.</summary>
    internal Task<DatabaseTransaction> Staged => _started.Task;

    /// <summary>Gets the editor's connection when it owns the transaction.</summary>
    internal DatabaseConnection? Connection => _connection;

    /// <summary>Starts a transaction after earlier writers finished.</summary>
    /// <param name="store">Database to change.</param>
    /// <param name="connection">Editor connection, or null for direct staging.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The open transaction.</returns>
    internal static async ValueTask<NativeTransaction> BeginAsync(NativeStore store, DatabaseConnection? connection, CancellationToken cancellationToken)
    {
        var turn = await store.Writer.EnterAsync(cancellationToken).ConfigureAwait(false);
        if (connection is not null)
        {
            try
            {
                _ = await connection.ExecuteSqlAsync("BEGIN", cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                turn.Dispose();
                throw;
            }
        }

        var transaction = new NativeTransaction(store, turn, connection);
        if (connection is null && await Task.WhenAny(transaction.Staged, transaction._writing).ConfigureAwait(false) == transaction._writing)
        {
            transaction.Close();
            _ = await transaction._writing.ConfigureAwait(false);
        }

        store.Writer.Open = transaction;
        return transaction;
    }

    /// <summary>Keeps the changes. Storing them cannot be stopped, because the outcome would be unknown.</summary>
    /// <param name="cancellationToken">Undoes the changes when it is signalled already.</param>
    /// <returns>Completion of the commit.</returns>
    internal async ValueTask CommitAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = _ending.TrySetResult(!cancellationToken.IsCancellationRequested);
            if (_connection is not null)
            {
                _ = await _connection.ExecuteSqlAsync(cancellationToken.IsCancellationRequested ? Undo : "COMMIT", CancellationToken.None).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            _ = await _writing.ConfigureAwait(false);
        }
        catch
        {
            // A connection keeps a transaction that it could not store, and would refuse every later statement.
            if (_connection is { InTransaction: true })
            {
                _ = await _connection.ExecuteSqlAsync(Undo, CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
        finally
        {
            Close();
        }
    }

    /// <summary>Undoes the changes. Does nothing when the transaction has ended.</summary>
    /// <returns>Completion of the change.</returns>
    internal async ValueTask RollbackAsync()
    {
        try
        {
            _ = _ending.TrySetResult(false);
            if (_connection is not null && _connection.InTransaction)
            {
                _ = await _connection.ExecuteSqlAsync(Undo, CancellationToken.None).ConfigureAwait(false);
            }

            await ((Task)_writing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        finally
        {
            Close();
        }
    }

    /// <summary>Publishes the staged database and waits for the decision of the user.</summary>
    /// <param name="staged">Staged database.</param>
    /// <param name="cancellationToken">Not used, because only the decision ends the transaction.</param>
    /// <returns>Completion of the staging.</returns>
    /// <exception cref="OperationCanceledException">The changes are not kept.</exception>
    private async ValueTask StageAsync(DatabaseTransaction staged, CancellationToken cancellationToken)
    {
        _started.SetResult(staged);
        if (!await _ending.Task.ConfigureAwait(false))
        {
            throw new OperationCanceledException("The transaction was rolled back.");
        }
    }

    /// <summary>Lets the next writer in.</summary>
    private void Close()
    {
        Store.Writer.Open = null;
        _turn.Dispose();
    }
}
