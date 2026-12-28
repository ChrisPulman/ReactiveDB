// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Native;

/// <summary>
/// The connection of one editor to a ReactiveDB database: its current schema, the attachments of the session and its open transaction.
/// One script runs at a time.
/// </summary>
/// <param name="store">Database of the session.</param>
/// <param name="attachments">Databases attached to the session.</param>
internal sealed class NativeChannel(NativeStore store, NativeAttachments attachments) : IQueryChannel
{
    /// <summary>Message after a transaction whose end is part of the script.</summary>
    private const string Started = "Transaction started.";

    /// <summary>Message after a transaction that waits for the user.</summary>
    private const string StartedOpen =
        "Transaction started. It stays open until this tab runs COMMIT to keep the changes, or ROLLBACK to undo them. Nothing else can change the database until then.";

    /// <summary>Message after the changes were kept.</summary>
    private const string Committed = "Committed.";

    /// <summary>Message after the changes were undone.</summary>
    private const string RolledBack = "Rolled back.";

    /// <summary>Connection and current database of the editor.</summary>
    private readonly NativeSelection _selection = new(store, attachments);

    /// <summary>Statement execution outside an open transaction, created on first use.</summary>
    private NativeRunner? _runner;

    /// <summary>Open transaction, or null.</summary>
    private NativeTransaction? _transaction;

    /// <inheritdoc/>
    public bool InTransaction => _transaction is { IsOpen: true };

    /// <summary>Gets the current database and schema of the editor.</summary>
    internal NativeScope Scope => _selection.Scope;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var statements = SqlScript.Split(sql);
        var next = 0;
        var began = false;
        var completed = false;
        try
        {
            while (next < statements.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _selection.ConnectAsync(cancellationToken).ConfigureAwait(false);
                var first = next;
                next++;
                if (InTransaction || NativeStatement.Route(statements[first]) is not NativeRoute.Begin)
                {
                    yield return await RunBusyAsync(statements[first], options, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var end = FindEnd(statements, first);
                if (end > first && UsesSavepoints(statements, first, end))
                {
                    next = end + 1;
                    yield return await RunBatchAsync(statements[first..next], cancellationToken).ConfigureAwait(false);
                    continue;
                }

                _transaction = await NativeTransaction.BeginAsync(attachments.Writable(Scope.Catalog), _selection.TransactionConnection, cancellationToken).ConfigureAwait(false);
                began = true;
                yield return new(statements[first], null, 0, end > first ? Started : StartedOpen);
            }

            completed = true;
            if (_transaction is { } open)
            {
                open.IsWaiting = true;
            }
        }
        finally
        {
            // A script that fails or stops before its own COMMIT leaves nothing behind.
            if (began && !completed)
            {
                await RollBackAsync().ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await RollBackAsync().ConfigureAwait(false);
        await _selection.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Finds the statement that ends a transaction.</summary>
    /// <param name="statements">Script.</param>
    /// <param name="first">Index of the start.</param>
    /// <returns>The index of the end, or -1 when the script leaves the transaction open.</returns>
    private static int FindEnd(List<string> statements, int first)
    {
        for (var index = first + 1; index < statements.Count; index++)
        {
            if (NativeStatement.Route(statements[index]) is NativeRoute.Commit or NativeRoute.Rollback)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Reports whether part of a script marks points to return to.</summary>
    /// <param name="statements">Script.</param>
    /// <param name="first">First index.</param>
    /// <param name="last">Last index.</param>
    /// <returns>Whether a savepoint is used.</returns>
    private static bool UsesSavepoints(List<string> statements, int first, int last)
    {
        for (var index = first; index <= last; index++)
        {
            if (NativeStatement.Route(statements[index]) is NativeRoute.Savepoint)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates the error for a transaction that leaves its database.</summary>
    /// <returns>The error.</returns>
    private static InvalidOperationException OtherDatabase() =>
        new("A transaction can use only the database that was current when it started. End it first, or select the other database with USE before BEGIN.");

    /// <summary>Runs a statement in the editor's connection while retaining statement-level failure recovery.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="sql">Statement text.</param>
    /// <param name="isPrepared">Whether the statement runs a prepared one.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The statement outcome.</returns>
    private static async ValueTask<StatementResult> StageConnectionAsync(DatabaseConnection connection, string sql, bool isPrepared, ExecutionOptions options, CancellationToken cancellationToken)
    {
        var text = SqlMarkers.Inline(sql, options.Parameters);
        var kind = isPrepared ? await NativeRunner.PreparedKindAsync(sql, connection, cancellationToken).ConfigureAwait(false) : SqlScript.Classify(sql);
        if (kind is StatementKind.Query)
        {
            var rows = connection.QuerySql(RowLimit.Apply(text, options.RowLimit), cancellationToken);
            return NativeRows.Create(sql, rows, cancellationToken, () => connection.QuerySql(NativeRows.Description(text), cancellationToken));
        }

        const string savepoint = "SAVEPOINT desktop_statement";
        _ = await connection.ExecuteSqlAsync(savepoint, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await new NativeWrite(sql, text, connection, kind).RunAsync(null, cancellationToken).ConfigureAwait(false);
            _ = await connection.ExecuteSqlAsync("RELEASE desktop_statement", cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch
        {
            _ = await connection.ExecuteSqlAsync("ROLLBACK TO desktop_statement", CancellationToken.None).ConfigureAwait(false);
            _ = await connection.ExecuteSqlAsync("RELEASE desktop_statement", CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Runs one statement while memory is not trimmed.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Its outcome.</returns>
    private async ValueTask<StatementResult> RunBusyAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken)
    {
        using var running = MemoryTrim.Shared.BeginQuery();
        return await RunAsync(sql, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs one statement, in the open transaction when there is one.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Its outcome.</returns>
    /// <exception cref="InvalidOperationException">The statement cannot run inside a transaction.</exception>
    private async ValueTask<StatementResult> RunAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken)
    {
        if (_transaction is not { IsOpen: true } transaction)
        {
            _runner ??= new(store, attachments, _selection);
            return await _runner.RunAsync(sql, options, cancellationToken).ConfigureAwait(false);
        }

        var route = NativeStatement.Route(sql);
        switch (route)
        {
            case NativeRoute.Commit:
            {
                _transaction = null;
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new(sql, null, 0, Committed);
            }

            case NativeRoute.Rollback:
            {
                await RollBackAsync().ConfigureAwait(false);
                return new(sql, null, 0, RolledBack);
            }

            case NativeRoute.Begin:
            {
                throw new InvalidOperationException("A transaction is already open in this tab. Run COMMIT or ROLLBACK first.");
            }

            case NativeRoute.Savepoint:
            {
                throw new InvalidOperationException("Savepoints work only when one script contains the whole transaction from BEGIN to COMMIT and no query.");
            }

            case NativeRoute.Use or NativeRoute.Attach or NativeRoute.Detach or NativeRoute.Maintenance or NativeRoute.Files:
            {
                throw new InvalidOperationException("This statement cannot run inside a transaction. Run COMMIT or ROLLBACK first.");
            }

            default:
            {
                return await StageAsync(transaction, sql, route is NativeRoute.Execute, options, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Runs one statement inside the open transaction. A statement that fails changes nothing, and the transaction stays open.</summary>
    /// <param name="transaction">Open transaction.</param>
    /// <param name="sql">Statement text.</param>
    /// <param name="isPrepared">Whether the statement runs a prepared one.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Its outcome.</returns>
    private async ValueTask<StatementResult> StageAsync(NativeTransaction transaction, string sql, bool isPrepared, ExecutionOptions options, CancellationToken cancellationToken)
    {
        var (scope, target) = await _selection.BindAsync(sql, cancellationToken).ConfigureAwait(false);
        if (target is null || target.Catalog != scope.Catalog)
        {
            throw OtherDatabase();
        }

        if (transaction.Connection is { } connection)
        {
            return await StageConnectionAsync(connection, sql, isPrepared, options, cancellationToken).ConfigureAwait(false);
        }

        NativeRunner.RefuseTemporary(sql, scope);
        var staged = await transaction.Staged.ConfigureAwait(false);
        var kind = isPrepared
            ? await NativeRunner.PreparedKindAsync(sql, _selection.Connection, cancellationToken).ConfigureAwait(false)
            : SqlScript.Classify(sql);
        var statement = isPrepared ? SqlMarkers.Inline(target.Sql, options.Parameters) : target.Sql;
        if (kind is not StatementKind.Query)
        {
            return await new NativeWrite(sql, statement, staged, kind).RunAsync(options.Parameters, cancellationToken).ConfigureAwait(false);
        }

        var text = RowLimit.Apply(statement, options.RowLimit);
        var bound = options.Parameters is null ? null : SqlMarkers.Bind(text, options.Parameters);
        var rows = bound is null ? staged.QuerySql(text, cancellationToken) : bound.Query(staged, cancellationToken);
        return NativeRows.Create(sql, rows, cancellationToken, () => staged.QuerySql(NativeRows.Description(SqlMarkers.Inline(statement, options.Parameters)), cancellationToken));
    }

    /// <summary>Runs an atomic script with savepoints as one unit.</summary>
    /// <param name="statements">Statements from the start to the end of the transaction.</param>
    /// <param name="cancellationToken">Undoes the script.</param>
    /// <returns>The total outcome.</returns>
    /// <exception cref="InvalidOperationException">The script reads rows or names several databases.</exception>
    private async ValueTask<StatementResult> RunBatchAsync(List<string> statements, CancellationToken cancellationToken)
    {
        var connection = _selection.TransactionConnection;
        var bound = new List<string>(statements.Count);
        foreach (var statement in statements)
        {
            if (SqlScript.Classify(statement) is StatementKind.Query or StatementKind.Returning)
            {
                throw new InvalidOperationException("A transaction with savepoints cannot return rows. Remove the query, or the savepoints.");
            }

            var (scope, target) = await _selection.BindAsync(statement, cancellationToken).ConfigureAwait(false);
            bound.Add(target is not null && target.Catalog == scope.Catalog ? target.Sql : throw OtherDatabase());
            if (connection is null)
            {
                NativeRunner.RefuseTemporary(statement, scope);
            }
        }

        // Each separator starts a new line because a statement can end with a comment.
        var database = attachments.Writable(Scope.Catalog);
        var affected = connection is null
            ? await database.BatchAsync(string.Join("\n;\n", bound), cancellationToken).ConfigureAwait(false)
            : await database.Writer.RunAsync(token => NativeBatch.RunAsync(connection, statements, token), cancellationToken).ConfigureAwait(false);
        return new(string.Join(";\n", statements), null, affected, NativeStatement.Route(statements[^1]) is NativeRoute.Rollback ? RolledBack : Committed);
    }

    /// <summary>Undoes the open transaction, if there is one.</summary>
    /// <returns>Completion of the change.</returns>
    private async ValueTask RollBackAsync()
    {
        if (_transaction is not { } transaction)
        {
            return;
        }

        _transaction = null;
        await transaction.RollbackAsync().ConfigureAwait(false);
    }
}
