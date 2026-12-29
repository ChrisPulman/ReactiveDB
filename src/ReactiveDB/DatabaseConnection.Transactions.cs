// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Control = ReactiveDB.SqlScriptSyntax.TransactionControl;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Serializes SQL transaction control with connection writes.</summary>
public sealed partial class DatabaseConnection
{
    /// <summary>Private staging area until commit or disposal.</summary>
    private volatile SqlConnectionTransaction? _transaction;

    /// <summary>Gets a value indicating whether the connection owns an active or failed transaction.</summary>
    public bool InTransaction => _transaction is not null;

    /// <summary>Rejects overlap without waiting on a callback running on this connection.</summary>
    /// <exception cref="InvalidOperationException">Another operation is running.</exception>
    private void Enter()
    {
        if (!_gate.Reader.TryRead(out _))
        {
            throw new InvalidOperationException("A connection operation is already in progress.");
        }
    }

    /// <summary>Waits for earlier operations in autocommit mode, and rejects overlap inside a transaction.</summary>
    /// <param name="token">Cancellation while waiting.</param>
    /// <returns>Completion once the connection is owned.</returns>
    /// <exception cref="InvalidOperationException">Another operation of the open transaction is running.</exception>
    private async ValueTask EnterAsync(CancellationToken token)
    {
        if (InTransaction)
        {
            Enter();
            return;
        }

        _ = await _gate.Reader.ReadAsync(token).ConfigureAwait(false);
    }

    /// <summary>Protects the selected database and attachment set.</summary>
    /// <exception cref="InvalidOperationException">A transaction is already open.</exception>
    private void RequireIdle()
    {
        if (InTransaction)
        {
            throw new InvalidOperationException("A transaction is already open.");
        }
    }

    /// <summary>Executes one control or command under the connection gate.</summary>
    /// <param name="sql">Prepared text.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    /// <exception cref="InvalidOperationException">Transaction state prohibits the command.</exception>
    /// <exception cref="ArgumentException">Invalid control syntax.</exception>
    private async ValueTask<long> ExecuteLockedAsync(string sql, CancellationToken token)
    {
        var state = State;
        var (control, name) = SqlScriptSyntax.GetTransactionControl(SqlComments.Normalize(sql).Trim().TrimEnd(';').TrimEnd());
        if (control == Control.None)
        {
            if (SqlCheckpoint.TryParse(sql, out var catalog))
            {
                return await CheckpointLockedAsync(catalog, state, token).ConfigureAwait(false);
            }

            if (SqlCatalogSelection.Parse(sql, _primary, state.Bindings, state.Selection) is { } selection)
            {
                RequireIdle();
                _state = new(state.Bindings, selection);
                return 0;
            }

            var (executor, statement) = BindWrite(sql, state);
            return await executor.ExecuteSqlAsync(statement, token).ConfigureAwait(false);
        }

        if (control == Control.Invalid)
        {
            throw new ArgumentException("Invalid transaction control.", nameof(sql));
        }

        if (control == Control.Begin)
        {
            Begin(state.Selection);
            return 0;
        }

        var active = _transaction ?? throw new InvalidOperationException("No transaction is open.");
        if (control == Control.Commit)
        {
            await active.CommitAsync(token).ConfigureAwait(false);
        }
        else if (control != Control.Rollback)
        {
            active.ChangeSavepoint(control, name);
            return 0;
        }

        _transaction = null;
        return 0;
    }

    /// <summary>Opens a transaction on the primary database that keeps the selected schema.</summary>
    /// <param name="selection">Selection by USE, or null for the defaults of the primary database.</param>
    /// <exception cref="InvalidOperationException">A transaction is open, or an attached database is selected.</exception>
    private void Begin(SqlCatalogSelection? selection)
    {
        RequireIdle();
        if (selection is not null && selection.Database != _primary)
        {
            throw new InvalidOperationException("Explicit transactions require the default catalog. Select one of its schemas before BEGIN.");
        }

        _transaction = new(_primary.Executor, _primary.Current, selection?.Path);
    }

    /// <summary>Checks checkpoint ownership and dispatches to its selected catalog.</summary>
    /// <param name="catalog">Explicit catalog, or null for current selection.</param>
    /// <param name="state">Captured attachment state.</param>
    /// <param name="token">Checkpoint cancellation.</param>
    /// <returns>Zero affected rows after durable checkpoint publication.</returns>
    /// <exception cref="InvalidOperationException">The target is read-only or a transaction is open.</exception>
    private ValueTask<long> CheckpointLockedAsync(string? catalog, CatalogState state, CancellationToken token)
    {
        RequireIdle();
        var target = CheckpointTarget(catalog, state);
        if (target.ReadOnly)
        {
            throw new InvalidOperationException("A read-only catalog cannot be checkpointed.");
        }

        return target.Executor.Store.ExecuteSqlAsync("CHECKPOINT", token);
    }

    /// <summary>Resolves a maintenance command's optional catalog argument.</summary>
    /// <param name="catalog">Explicit catalog, or null for current selection.</param>
    /// <param name="state">Captured attachment state.</param>
    /// <returns>Selected database handle.</returns>
    /// <exception cref="KeyNotFoundException">The requested catalog is unknown.</exception>
    private SqlAttachedDatabase CheckpointTarget(string? catalog, CatalogState state)
    {
        if (catalog is null)
        {
            return state.Selection?.Database ?? _primary;
        }

        if (catalog.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            return _primary;
        }

        return state.Bindings.TryGetValue(catalog, out var attached)
            ? attached
            : throw new KeyNotFoundException($"Unknown catalog '{catalog}'.");
    }

    /// <summary>Routes mutations through the private writer when a transaction is open.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="state">Captured catalog.</param>
    /// <returns>Destination and rewritten statement.</returns>
    /// <exception cref="InvalidOperationException">An attached write would escape the transaction.</exception>
    private (ISqlReturningExecutor Executor, string Statement) BindWrite(string sql, CatalogState state)
    {
        // The staged catalog resolves unqualified names itself, because it alone knows the objects that the transaction has created.
        var (executor, statement) = SqlAttachmentWrite.Bind(sql, _primary, state.Bindings, _transaction is null ? state.Selection : null);
        if (_transaction is { } active)
        {
            active.RequireActive();
            if (executor != _primary.Executor)
            {
                throw new InvalidOperationException("A transaction cannot write to another catalog.");
            }

            return (active, statement);
        }

        return (executor, statement);
    }

    /// <summary>Executes one projected mutation.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Projected rows.</returns>
    private ValueTask<IReadOnlyList<Row>> ReturningLockedAsync(string sql, CancellationToken token)
    {
        var (executor, statement) = BindWrite(sql, State);
        return executor.ExecuteReturningAsync(statement, token);
    }
}
