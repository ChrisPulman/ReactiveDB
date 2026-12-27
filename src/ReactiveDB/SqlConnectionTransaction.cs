// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Control = ReactiveDB.SqlScriptSyntax.TransactionControl;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Owns staged data across calls without holding a storage lock or replaying SQL.</summary>
/// <param name="owner">Primary writer.</param>
/// <param name="basis">Snapshot pinned by BEGIN.</param>
internal sealed class SqlConnectionTransaction(ISqlReturningExecutor owner, DatabaseSnapshot basis) : ISqlReturningExecutor
{
    /// <summary>Staged catalog and transaction clock.</summary>
    private readonly DatabaseTransaction _staged = new(basis, owner is DatabaseFile or PooledCatalog { IsFile: true });

    /// <summary>Live captures, newest last.</summary>
    private readonly List<(string Name, DatabaseTransaction.Savepoint State, long Affected)> _points = [];

    /// <summary>Blocks execution until rollback.</summary>
    private volatile bool _failed;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken) =>
        StageAsync(sql, null, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<Row>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var rows = new List<Row>();
        _ = await StageAsync(sql, rows, cancellationToken).ConfigureAwait(false);
        return rows;
    }

    /// <summary>Rejects ordinary work after execution failure.</summary>
    /// <exception cref="InvalidOperationException">A rollback is required.</exception>
    internal void RequireActive()
    {
        if (_failed)
        {
            throw new InvalidOperationException("Transaction aborted. Roll back before continuing.");
        }
    }

    /// <summary>Binds against the staged catalog immediately.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Rows from the statement snapshot.</returns>
    internal IAsyncEnumerable<Row> Query(string sql, CancellationToken token)
    {
        RequireActive();
        token.ThrowIfCancellationRequested();
        return new TransactionRows(this, _staged.QuerySql(sql, token));
    }

    /// <summary>Restores the most recent matching capture or changes its lifetime.</summary>
    /// <param name="control">Savepoint operation.</param>
    /// <param name="name">Decoded identifier.</param>
    internal void ChangeSavepoint(Control control, string name)
    {
        if (control != Control.Restore)
        {
            RequireActive();
        }

        if (control == Control.Save)
        {
            _points.Add((name, _staged.CaptureSavepoint(), 0));
            return;
        }

        var index = SqlScriptSyntax.FindSavepoint(_points, name);
        if (control == Control.Restore)
        {
            _staged.RestoreSavepoint(_points[index].State);
            _failed = false;
            index++;
        }

        _points.RemoveRange(index, _points.Count - index);
    }

    /// <summary>Publishes through the normal optimistic writer including its final conflict check.</summary>
    /// <param name="token">Commit cancellation.</param>
    /// <returns>Completion of publication.</returns>
    internal async ValueTask CommitAsync(CancellationToken token)
    {
        RequireActive();
        try
        {
            if (owner is PooledCatalog pooled)
            {
                await pooled.CommitAsync(_staged, token).ConfigureAwait(false);
                return;
            }

            _ = owner is Database memory
                ? await memory.WriteAsync(PublishAsync, token).ConfigureAwait(false)
                : await ((DatabaseFile)owner).WriteAsync(PublishAsync, token).ConfigureAwait(false);
        }
        catch
        {
            _failed = true;
            _points.Clear();
            throw;
        }
    }

    /// <summary>Transfers staged changes only if the writer captured the original version.</summary>
    /// <param name="target">Storage transaction.</param>
    /// <param name="token">Publication cancellation.</param>
    /// <returns>Completion of the transfer.</returns>
    /// <exception cref="InvalidOperationException">A competing writer committed.</exception>
    private ValueTask PublishAsync(DatabaseTransaction target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(target.Basis, _staged.Basis))
        {
            throw new InvalidOperationException("Transaction conflict. A newer catalog version has committed.");
        }

        target.RestoreSavepoint(_staged.CaptureSavepoint());
        return ValueTask.CompletedTask;
    }

    /// <summary>Restores the statement boundary on failure.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="output">Optional projection destination.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> StageAsync(string sql, List<Row>? output, CancellationToken token)
    {
        var before = _staged.CaptureSavepoint();
        try
        {
            if (owner is PooledCatalog && !SqlSession.IsQueryVariable(sql) && basis.Session.TryApply(sql, before.Definitions))
            {
                return 0;
            }

            var count = await _staged.ExecuteCoreAsync(sql, output, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return count;
        }
        catch (Exception error)
        {
            _staged.RestoreSavepoint(before);
            SqlDiagnostic.Attach(error, sql);
            _failed = SqlDiagnostic.Get(error)!.Category is not (SqlDiagnosticCategory.Syntax or SqlDiagnosticCategory.Binding or SqlDiagnosticCategory.Catalog);
            throw;
        }
    }

    /// <summary>Forwards enumeration cancellation directly to the bound source.</summary>
    /// <param name="transaction">Enclosing frame.</param>
    /// <param name="rows">Bound source.</param>
    private sealed class TransactionRows(SqlConnectionTransaction transaction, IAsyncEnumerable<Row> rows) : IAsyncEnumerable<Row>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            new Cursor(transaction, rows.GetAsyncEnumerator(cancellationToken));
    }

    /// <summary>Marks deferred execution errors before propagating them.</summary>
    /// <param name="transaction">Enclosing frame.</param>
    /// <param name="inner">Bound cursor.</param>
    private sealed class Cursor(SqlConnectionTransaction transaction, IAsyncEnumerator<Row> inner) : IAsyncEnumerator<Row>
    {
        /// <inheritdoc/>
        public Row Current => inner.Current;

        /// <inheritdoc/>
        public async ValueTask<bool> MoveNextAsync()
        {
            try
            {
                return await inner.MoveNextAsync().ConfigureAwait(false);
            }
            catch
            {
                transaction._failed = true;
                throw;
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
