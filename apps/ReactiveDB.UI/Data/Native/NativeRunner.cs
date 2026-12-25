// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Runs single statements of one editor outside a transaction that the user opened.</summary>
/// <param name="store">Database of the session.</param>
/// <param name="attachments">Databases attached to the session.</param>
/// <param name="selection">Connection and current database of the editor.</param>
internal sealed class NativeRunner(NativeStore store, NativeAttachments attachments, NativeSelection selection)
{
    /// <summary>Statements about attachments and maintenance.</summary>
    private readonly NativeCommands _commands = new(store, attachments, selection);

    /// <summary>Finds out how a prepared statement must run.</summary>
    /// <param name="sql">EXECUTE statement.</param>
    /// <param name="snapshot">State of the database that holds it.</param>
    /// <param name="cancellationToken">Stops the lookup.</param>
    /// <returns>The kind of the prepared text. Unknown names count as queries, whose error explains the problem.</returns>
    internal static async ValueTask<StatementKind> PreparedKindAsync(string sql, DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        var name = NativeStatement.SecondWord(sql);
        const string query = "SELECT name, statement FROM reactivedb_prepared_statements()";
        await foreach (var row in snapshot.QuerySql(query, cancellationToken).ConfigureAwait(false))
        {
            if (name.Equals(row["name"] as string, StringComparison.OrdinalIgnoreCase))
            {
                return SqlScript.Classify((string)row["statement"]!);
            }
        }

        return StatementKind.Query;
    }

    /// <summary>Runs one statement.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Its outcome.</returns>
    /// <exception cref="InvalidOperationException">The statement ends a transaction that was never started.</exception>
    internal ValueTask<StatementResult> RunAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken) => NativeStatement.Route(sql) switch
    {
        NativeRoute.Use => selection.UseAsync(sql, cancellationToken),
        NativeRoute.Attach => _commands.AttachAsync(sql, cancellationToken),
        NativeRoute.Detach => _commands.DetachAsync(sql, cancellationToken),
        NativeRoute.Maintenance => _commands.MaintainAsync(sql, cancellationToken),
        NativeRoute.Files => QueryFilesAsync(sql, options, cancellationToken),
        NativeRoute.Execute => ExecutePreparedAsync(sql, options, cancellationToken),
        NativeRoute.Commit or NativeRoute.Rollback or NativeRoute.Savepoint => throw new InvalidOperationException("No transaction is open in this tab. Start one with BEGIN."),
        _ when SqlScript.Classify(sql) is StatementKind.Query => QueryAsync(sql, options, cancellationToken),
        var route => ChangeAsync(sql, route is NativeRoute.Database, options, cancellationToken),
    };

    /// <summary>Reports whether a statement uses a temporary table, which a connection cannot find once a schema is selected.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="scope">Current scope with its names.</param>
    /// <returns>Whether one is named.</returns>
    private static bool UsesTemporary(string sql, NativeScope scope)
    {
        foreach (var name in scope.Temporary)
        {
            if (NativeStatement.Mentions(sql, name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Runs one write in turn with the other writers of its database.</summary>
    /// <param name="database">Database that changes.</param>
    /// <param name="write">Statement and the part of ReactiveDB that runs it.</param>
    /// <param name="options">Parameters.</param>
    /// <param name="cancellationToken">Stops waiting or writing.</param>
    /// <returns>Its outcome.</returns>
    private static async ValueTask<StatementResult> WriteAsync(NativeStore database, NativeWrite write, ExecutionOptions options, CancellationToken cancellationToken)
    {
        if (!NativeStatement.ChangesOnlySettings(write.Text))
        {
            return await database.Writer.RunAsync(token => write.RunAsync(options.Parameters, token), cancellationToken).ConfigureAwait(false);
        }

        var result = await write.RunAsync(options.Parameters, cancellationToken).ConfigureAwait(false);
        var isShared = NativeStatement.StartsWith(write.Text, "SET") || NativeStatement.StartsWith(write.Text, "RESET");
        return isShared ? result with { Message = "The setting applies to every tab of this database until it is closed." } : result;
    }

    /// <summary>Runs a query through the connection, or directly on one database when it has parameters.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Its rows.</returns>
    /// <exception cref="InvalidOperationException">A query with parameters reads several databases.</exception>
    private async ValueTask<StatementResult> QueryAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken)
    {
        if (options.Parameters is not { } parameters || SqlMarkers.Find(sql).Count == 0)
        {
            var connection = selection.Connection;
            var rows = connection.QuerySql(RowLimit.Apply(sql, options.RowLimit), cancellationToken);
            return NativeRows.Create(sql, rows, cancellationToken, () => connection.QuerySql(NativeRows.Description(sql), cancellationToken));
        }

        var (_, target) = await selection.BindAsync(sql, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            throw new InvalidOperationException("Parameters work only when a query reads one database. Write the values into the query instead.");
        }

        var bound = SqlMarkers.Bind(RowLimit.Apply(target.Sql, options.RowLimit), parameters)!;
        var snapshot = attachments.Store(target.Catalog).Current;
        return NativeRows.Create(
            sql,
            bound.Query(snapshot, cancellationToken),
            cancellationToken,
            () => snapshot.QuerySql(NativeRows.Description(SqlMarkers.Inline(target.Sql, parameters)), cancellationToken));
    }

    /// <summary>Runs a statement that changes something, through the connection or directly on the database that it names.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="needsDatabase">Whether a connection cannot run it.</param>
    /// <param name="options">Parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Its outcome.</returns>
    private async ValueTask<StatementResult> ChangeAsync(string sql, bool needsDatabase, ExecutionOptions options, CancellationToken cancellationToken)
    {
        var (scope, target) = await selection.BindAsync(sql, cancellationToken).ConfigureAwait(false);
        var kind = SqlScript.Classify(sql);
        var isUnchanged = scope.IsMain && target?.Catalog == scope.Catalog && target?.Sql.Length == sql.Length;
        var database = attachments.Writable(target is null ? scope.Catalog : target.Catalog);
        var write = target is not null && (needsDatabase || isUnchanged || UsesTemporary(sql, scope))
            ? new NativeWrite(sql, target.Sql, database.Executor, kind)
            : new NativeWrite(sql, sql, selection.Connection, kind);
        return await WriteAsync(database, write, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a prepared statement on the database that holds it, because a connection with attachments cannot.</summary>
    /// <param name="sql">EXECUTE statement.</param>
    /// <param name="options">Parameters.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Its outcome.</returns>
    private async ValueTask<StatementResult> ExecutePreparedAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken)
    {
        var snapshot = selection.Database.Current;
        var kind = await PreparedKindAsync(sql, snapshot, cancellationToken).ConfigureAwait(false);
        var text = SqlMarkers.Inline(sql, options.Parameters);
        if (kind is StatementKind.Query)
        {
            return NativeRows.Create(sql, snapshot.QuerySql(text, cancellationToken), cancellationToken);
        }

        var database = attachments.Writable(selection.Scope.Catalog);
        return await WriteAsync(database, new(sql, text, database.Executor, kind), options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a query that reads files in the working folder.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Its rows.</returns>
    /// <exception cref="InvalidOperationException">The folder is missing, the statement also writes, or it reads several databases.</exception>
    private async ValueTask<StatementResult> QueryFilesAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken)
    {
        if (SqlScript.Classify(sql) is not StatementKind.Query)
        {
            throw new InvalidOperationException(
                "A statement that reads files cannot also change the database. Run only the query. Then open the menu … above the editor, and select 'Save rows as a table'.");
        }

        var folder = store.WorkingFolder ?? throw new InvalidOperationException(
            "Queries can only read files in the working folder, and this database has none. Right-click it in the explorer, and select 'Data sources' and 'Working folder'.");
        var (_, target) = await selection.BindAsync(sql, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            throw new InvalidOperationException("Files can be combined with the tables of one database only. Copy the other table first.");
        }

        var complete = RowLimit.Apply(SqlMarkers.Inline(target.Sql, options.Parameters), options.RowLimit);
        var snapshot = attachments.Store(target.Catalog).Current;
        return NativeRows.Create(
            sql,
            FileQuery.RunAsync(snapshot, complete, folder, cancellationToken),
            cancellationToken,
            () => FileQuery.RunAsync(snapshot, NativeRows.Description(complete), folder, cancellationToken));
    }
}
