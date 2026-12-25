// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data;

/// <summary>A live relational database reached through its adapter.</summary>
/// <param name="provider">Adapter.</param>
/// <param name="connectionString">Provider settings, including any password.</param>
/// <param name="name">Display name.</param>
/// <param name="location">Location without credentials.</param>
/// <param name="isReadOnly">Whether changes are refused.</param>
internal sealed class ProviderSession(ProviderDialect provider, string connectionString, string name, string location, bool isReadOnly = false) : IDataSession
{
    /// <summary>Catalog reader, created when it is first used.</summary>
    private ISchemaCatalog? _catalog;

    /// <summary>Whether the source was closed. Reads that were running can end later.</summary>
    private volatile bool _isClosed;

    /// <inheritdoc/>
    public string Name { get; } = name;

    /// <inheritdoc/>
    public string Adapter => Provider.Name;

    /// <inheritdoc/>
    public string Location { get; } = location;

    /// <inheritdoc/>
    public bool IsReadOnly { get; } = isReadOnly;

    /// <inheritdoc/>
    public bool CanImport => !IsReadOnly;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <inheritdoc/>
    public ISqlDialect Dialect => SqlDialects.For(Provider);

    /// <inheritdoc/>
    public ISchemaCatalog Catalog => _catalog ??= Provider.Catalog(QueryAsync);

    /// <inheritdoc/>
    public IRowEditor? Editor => IsReadOnly ? null : new ServerRowEditor(Database, Provider, Dialect, ProviderCell.Read);

    /// <summary>Gets the adapter, which can be compared with <see cref="ProviderDialect.Sqlite"/> and the other known ones.</summary>
    internal ProviderDialect Provider { get; } = provider;

    /// <summary>Gets a value indicating whether the server is MariaDB instead of MySQL. It is known after the session was opened.</summary>
    internal bool IsMariaDb { get; private set; }

    /// <summary>Gets the database that the connection opens, or an empty string when the server chooses. The name of the session can be another one, which the user gave the connection.</summary>
    internal string DatabaseName { get; init; } = string.Empty;

    /// <summary>Gets the version reported by the source, or an empty string before the session was opened.</summary>
    internal string Version { get; private set; } = string.Empty;

    /// <summary>Gets a database that takes a pooled connection for each operation. Use <see cref="ProviderCell.Read"/> for its values.</summary>
    internal RelationalDatabase Database { get; } = provider.Connect(connectionString);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IQueryChannel OpenChannel() => new ProviderChannel(Provider, connectionString, true, IsReadOnly);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new ServerRelationReader(Database, Dialect, ProviderCell.Read);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => Catalog.BrowseAsync(parent, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => Catalog.DescribeAsync(relation, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>Tools use this method, so the script gets a scope of its own that ends with it. The result is the last one with rows.</remarks>
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        // Servers reset a connection when it returns to the pool. SQLite does not, so its settings and transactions would reach the next user.
        var channel = new ProviderChannel(Provider, connectionString, Provider == ProviderDialect.Sqlite, IsReadOnly);
        return ProviderResult.RunAsync(Provider, channel, sql, cancellationToken);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string SelectSql(CatalogItem relation) => $"SELECT * FROM {Provider.Relation(relation)};";

    /// <inheritdoc/>
    public ValueTask<long> StoreAsync(StoreRequest request, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        RequireChanges();
        return ProviderStore.StoreAsync(Provider, connectionString, request, rows, progress, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        var columns = Array.ConvertAll(rows.Names, static column => new ColumnModel(column, string.Empty));
        return StoreAsync(new(new(CatalogKind.Table, table), StoreMode.Create, columns, []), rows, progress, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _isClosed = true;
        return ProviderConnection.ClearPoolAsync(Provider, connectionString);
    }

    /// <summary>Reports whether a schema is named after the opened database, as the own schema of a MySQL source is. A source without a server has no other name than its own.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsNamedLikeDatabase(IDataSession session, string? schema) =>
        schema is { Length: > 0 } && schema == (session is ProviderSession provider ? provider.DatabaseName : session.Name);

    /// <summary>Connects once, so that failures appear before the session is shown, and learns what the server is.</summary>
    /// <param name="sql">Inexpensive statement that proves the source usable.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Completion of the check.</returns>
    internal async ValueTask VerifyAsync(string sql, CancellationToken cancellationToken)
    {
        try
        {
            var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var owned = connection.ConfigureAwait(false);
            _ = await connection.ExecuteAsync(sql, null, cancellationToken).ConfigureAwait(false);
            Version = connection.Version;
            IsMariaDb = connection.IsMariaDb;
        }
        catch
        {
            // The pool would keep a file open that turned out not to be a database.
            await ProviderConnection.ClearPoolAsync(Provider, connectionString).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Closes the unused connections, which a restarted server has forgotten, and connects again.</summary>
    /// <param name="cancellationToken">Cancels the connection.</param>
    /// <returns>Completion after the server has answered.</returns>
    internal async Task ReconnectAsync(CancellationToken cancellationToken)
    {
        await using (var connection = Provider.Open(connectionString))
        {
            switch (connection)
            {
                case Npgsql.NpgsqlConnection postgreSql:
                {
                    Npgsql.NpgsqlConnection.ClearPool(postgreSql);
                    break;
                }

                case MySqlConnector.MySqlConnection mySql:
                {
                    await MySqlConnector.MySqlConnection.ClearPoolAsync(mySql, cancellationToken).ConfigureAwait(false);
                    break;
                }

                case Microsoft.Data.SqlClient.SqlConnection sqlServer:
                {
                    Microsoft.Data.SqlClient.SqlConnection.ClearPool(sqlServer);
                    break;
                }
            }
        }

        await VerifyAsync("SELECT 1", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens another database of the same server with the same account and options.</summary>
    /// <param name="database">Database.</param>
    /// <param name="cancellationToken">Stops the connection.</param>
    /// <returns>A session of its own.</returns>
    internal async Task<ProviderSession> OpenDatabaseAsync(string database, CancellationToken cancellationToken)
    {
        var text = ProviderText.WithDatabase(Provider, connectionString, database);
        var session = new ProviderSession(Provider, text, database, $"{ServerLocation.Of(Location)}/{database}", IsReadOnly) { DatabaseName = database };
        await session.VerifyAsync("SELECT 1", cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>Reads named rows on a pooled connection.</summary>
    /// <param name="sql">Query, whose markers start with @ on every adapter.</param>
    /// <param name="parameters">Values by marker name, with or without the @, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values by column name without regard to case, read as they arrive.</returns>
    internal async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAsync(
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var owned = connection.ConfigureAwait(false);
        await foreach (var row in ProviderRows.ReadNamedAsync(connection, sql, parameters, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Reads positional rows on a pooled connection.</summary>
    /// <param name="sql">Query, whose markers start with @ on every adapter.</param>
    /// <param name="parameters">Values by marker name, with or without the @, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values in column order, read as they arrive.</returns>
    internal async IAsyncEnumerable<object?[]> RowsAsync(string sql, IReadOnlyDictionary<string, object?>? parameters, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var owned = connection.ConfigureAwait(false);
        await foreach (var row in ProviderRows.ReadAsync(connection, sql, parameters, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Applies several statements together, or none of them. MySQL commits statements that change the catalog at once.</summary>
    /// <param name="work">Runs the statements. A failure undoes them.</param>
    /// <param name="cancellationToken">Undoes the statements.</param>
    /// <returns>Completion of the commit.</returns>
    /// <exception cref="InvalidOperationException">The session only reads.</exception>
    internal async ValueTask TransactionAsync(Func<ProviderTransaction, CancellationToken, ValueTask> work, CancellationToken cancellationToken)
    {
        RequireChanges();
        var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var owned = connection.ConfigureAwait(false);
        await connection.BeginAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await work(new(connection), cancellationToken).ConfigureAwait(false);
            await connection.CommitAsync().ConfigureAwait(false);
        }
        catch
        {
            await connection.RollbackAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Lists the databases that this user can open on the same server.</summary>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Names in order, or none for a file.</returns>
    internal async ValueTask<List<string>> DatabasesAsync(CancellationToken cancellationToken)
    {
        var names = new List<string>();
        if (Provider.DatabaseSql is not { } sql)
        {
            return names;
        }

        await foreach (var row in RowsAsync(sql, null, cancellationToken).ConfigureAwait(false))
        {
            names.Add(CellText.Format(row[0]));
        }

        return names;
    }

    /// <summary>Takes a connection from the pool.</summary>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The open connection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask<ProviderConnection> OpenAsync(CancellationToken cancellationToken) => ProviderConnection.OpenAsync(Provider, connectionString, cancellationToken, ReturnAsync);

    /// <summary>Closes the pool once more when a connection returns to it after the source was closed. Otherwise the file would stay open, so that Windows refuses to delete it.</summary>
    /// <returns>Completion of the close.</returns>
    private ValueTask ReturnAsync() => _isClosed ? ProviderConnection.ClearPoolAsync(Provider, connectionString) : ValueTask.CompletedTask;

    /// <summary>Refuses to change a source that was opened for reading.</summary>
    /// <exception cref="InvalidOperationException">The session only reads.</exception>
    private void RequireChanges()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException("This connection is read-only, so nothing was changed. To make changes, open the source again without 'Refuse changes'.");
        }
    }
}
