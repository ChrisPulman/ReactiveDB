// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data;

/// <summary>Stores typed rows in a relational table, completely or not at all.</summary>
internal static class ProviderStore
{
    /// <summary>Advances a PostgreSQL sequence beyond the stored values, so that the next assigned value is free.</summary>
    private const string AdvanceSequence =
        "SELECT setval(sequence, largest) FROM (SELECT pg_get_serial_sequence(@table, @column)::regclass AS sequence, (SELECT max({0}) FROM {1}) AS largest) AS s "
        + "WHERE sequence IS NOT NULL AND largest > COALESCE(pg_sequence_last_value(sequence), 0)";

    /// <summary>Stores rows.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="text">Connection string.</param>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="rows">Typed rows in the column order of the request.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Undoes the work.</param>
    /// <returns>The number of added and changed rows.</returns>
    internal static async ValueTask<long> StoreAsync(
        ProviderDialect dialect,
        string text,
        StoreRequest request,
        RowShape rows,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        // Starting the enumeration releases the source even when the destination cannot be prepared.
        var source = rows.Rows.GetAsyncEnumerator(cancellationToken);
        await using var owned = source.ConfigureAwait(false);
        var hasRow = await source.MoveNextAsync().ConfigureAwait(false);
        Check(request, rows);
        var script = new StoreScript(dialect, request, rows.Types);
        var connection = await ProviderConnection.OpenAsync(dialect, ProviderText.Storing(dialect, text), cancellationToken).ConfigureAwait(false);
        await using var closing = connection.ConfigureAwait(false);
        await PrepareAsync(connection, request, cancellationToken).ConfigureAwait(false);
        var isCreated = request.Mode is StoreMode.Create && dialect.CommitsDesign;
        if (isCreated)
        {
            _ = await connection.ExecuteAsync(script.Create, null, cancellationToken).ConfigureAwait(false);
        }

        await connection.BeginAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (dialect == ProviderDialect.Sqlite)
            {
                // Rows can refer to later ones, so references are checked when everything is stored.
                _ = await connection.ExecuteAsync("PRAGMA defer_foreign_keys = ON", null, cancellationToken).ConfigureAwait(false);
            }

            if (request.Mode is not StoreMode.Append && !isCreated)
            {
                _ = await connection.ExecuteAsync(request.Mode is StoreMode.Create ? script.Create : script.Clear, null, cancellationToken).ConfigureAwait(false);
            }

            var stored = await WriteAsync(connection, script, hasRow ? source : null, progress, cancellationToken).ConfigureAwait(false);
            await AdvanceAsync(connection, script, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await connection.CommitAsync().ConfigureAwait(false);
            return stored;
        }
        catch
        {
            await connection.RollbackAsync().ConfigureAwait(false);
            if (isCreated)
            {
                await DropAsync(connection, text, script).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>Checks a request before anything is changed.</summary>
    /// <param name="request">Destination and treatment of existing rows.</param>
    /// <param name="rows">Typed rows.</param>
    /// <exception cref="ArgumentException">Columns and rows do not match, or the key is incomplete.</exception>
    private static void Check(StoreRequest request, RowShape rows)
    {
        if (request.Columns.Count == 0 || request.Columns.Count != rows.Types.Length)
        {
            const string column = "column";
            var (given, chosen) = (StatusText.Count(rows.Types.Length, column), StatusText.Count(request.Columns.Count, column));
            throw new ArgumentException($"The rows have {given}, but the table receives {chosen}. Choose one for each.", nameof(request));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in request.Columns)
        {
            _ = names.Add(column.Name);
        }

        foreach (var name in request.Key)
        {
            if (!names.Contains(name))
            {
                throw new ArgumentException($"The key column '{name}' receives no values. Choose a source column for it, or remove it from the key.", nameof(request));
            }
        }

        if (request.Conflict is not KeyConflict.Stop && request.Key.Count == 0)
        {
            throw new ArgumentException("Existing rows can only be recognized by key columns. Choose at least one.", nameof(request));
        }
    }

    /// <summary>Makes a MySQL server reject values it would otherwise change, and tables whose rows could not be restored.</summary>
    /// <param name="connection">Open connection without a transaction.</param>
    /// <param name="request">Destination.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion of the preparation.</returns>
    /// <exception cref="InvalidOperationException">The table cannot undo changes.</exception>
    private static async ValueTask PrepareAsync(ProviderConnection connection, StoreRequest request, CancellationToken cancellationToken)
    {
        if (connection.Dialect != ProviderDialect.MySql)
        {
            return;
        }

        const string settings = "SET SESSION sql_mode = CONCAT(@@SESSION.sql_mode, ',STRICT_ALL_TABLES,NO_AUTO_VALUE_ON_ZERO'), time_zone = '+00:00'";
        _ = await connection.ExecuteAsync(settings, null, cancellationToken).ConfigureAwait(false);
        const string engines =
            "SELECT COUNT(*) FROM information_schema.TABLES AS t JOIN information_schema.ENGINES AS e ON e.ENGINE = t.ENGINE "
            + "WHERE t.TABLE_SCHEMA = COALESCE(@schema, DATABASE()) AND t.TABLE_NAME = @table AND e.TRANSACTIONS <> 'YES'";
        var names = new Dictionary<string, object?>(StringComparer.Ordinal) { ["schema"] = request.Table.Schema, ["table"] = request.Table.Name };
        if (request.Mode is StoreMode.Replace && await connection.ProbeAsync(engines, names).ConfigureAwait(false) != 0)
        {
            throw new InvalidOperationException($"The storage engine of '{request.Table.Name}' cannot restore its rows after a failure, so nothing was replaced. Change the engine to InnoDB first.");
        }
    }

    /// <summary>Adds the rows directly, or compares them with the stored ones.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="script">Statements.</param>
    /// <param name="source">Rows, positioned on the first one, or null when there is none.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of added and changed rows.</returns>
    private static async ValueTask<long> WriteAsync(
        ProviderConnection connection,
        StoreScript script,
        IAsyncEnumerator<object?[]>? source,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        if (source is null)
        {
            return 0;
        }

        if (script.AcceptIdentity is { } accept)
        {
            _ = await connection.ExecuteAsync(accept, null, cancellationToken).ConfigureAwait(false);
        }

        if (!script.IsMerge)
        {
            return await SendAsync(connection, script.Table, script, source, progress, cancellationToken).ConfigureAwait(false);
        }

        _ = await connection.ExecuteAsync(script.CreateStage, null, cancellationToken).ConfigureAwait(false);
        _ = await SendAsync(connection, script.Stage, script, source, progress, cancellationToken).ConfigureAwait(false);
        var changed = script.Update is { } update ? await connection.ExecuteAsync(update, null, cancellationToken).ConfigureAwait(false) : 0;
        return changed + await connection.ExecuteAsync(script.Insert, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends rows in the fastest exact way of the source.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="table">Quoted table.</param>
    /// <param name="script">Names and types of the columns.</param>
    /// <param name="source">Rows, positioned on the first one.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of rows.</returns>
    private static ValueTask<long> SendAsync(
        ProviderConnection connection,
        string table,
        StoreScript script,
        IAsyncEnumerator<object?[]> source,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        if (connection.Dialect == ProviderDialect.PostgreSql)
        {
            return CopyWriter.WriteAsync(connection, $"COPY {table} ({script.Columns}) FROM STDIN", source, progress, cancellationToken);
        }

        var prefix = $"INSERT INTO {table} ({script.Columns}) VALUES ";
        return connection.Dialect == ProviderDialect.Sqlite
            ? InsertWriter.WriteEachAsync(connection, prefix, source, progress, cancellationToken)
            : InsertWriter.WriteGroupsAsync(connection, prefix, script.DeclaredTypes, source, progress, cancellationToken);
    }

    /// <summary>Moves PostgreSQL sequences past the stored values.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="script">Statements.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the change.</returns>
    private static async ValueTask AdvanceAsync(ProviderConnection connection, StoreScript script, CancellationToken cancellationToken)
    {
        if (connection.Dialect != ProviderDialect.PostgreSql)
        {
            return;
        }

        foreach (var name in script.Numbered)
        {
            var sql = AdvanceSequence.Replace("{0}", connection.Dialect.Quote(name), StringComparison.Ordinal).Replace("{1}", script.Table, StringComparison.Ordinal);
            var names = new Dictionary<string, object?>(StringComparer.Ordinal) { ["table"] = script.Table, ["column"] = name };
            _ = await connection.ExecuteAsync(sql, names, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Removes a table whose creation could not be undone. A second connection is used when the first was lost.</summary>
    /// <param name="connection">Connection that created the table.</param>
    /// <param name="text">Connection string.</param>
    /// <param name="script">Statements.</param>
    /// <returns>Completion of the attempt.</returns>
    private static async ValueTask DropAsync(ProviderConnection connection, string text, StoreScript script)
    {
        try
        {
            if (await connection.AnswersAsync(CancellationToken.None).ConfigureAwait(false))
            {
                _ = await connection.ExecuteAsync(script.Drop, null, CancellationToken.None).ConfigureAwait(false);
                return;
            }

            var other = await ProviderConnection.OpenAsync(connection.Dialect, text, CancellationToken.None).ConfigureAwait(false);
            await using var owned = other.ConfigureAwait(false);
            _ = await other.ExecuteAsync(script.Drop, null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (DbException error)
        {
            // The failure that stopped the work is more useful than this one.
            _ = error;
        }
    }
}
