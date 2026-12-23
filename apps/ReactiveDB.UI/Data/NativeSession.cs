// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data;

/// <summary>A ReactiveDB database file or in-memory database.</summary>
internal sealed class NativeSession : IDataSession
{
    /// <summary>Schema omitted from generated names.</summary>
    private const string MainSchema = "main";

    /// <summary>Name of the primary catalog.</summary>
    private const string PrimaryCatalog = "reactivedb";

    /// <summary>Rows bound by one generated INSERT.</summary>
    private const int InsertRows = 200;

    /// <summary>Largest number of values bound by one generated INSERT.</summary>
    private const int InsertValues = 4000;

    /// <summary>Types declared for imported columns.</summary>
    private static readonly SqlTypeNames TypeNames = new(
        "BOOLEAN",
        "INTEGER",
        "BIGINT",
        "DOUBLE",
        "DECIMAL(38,10)",
        "VARCHAR",
        "BLOB",
        "UUID",
        "DATE",
        "TIME",
        "TIMESTAMP",
        "TIMESTAMPTZ");

    /// <summary>Open database.</summary>
    private readonly NativeStore _store;

    /// <summary>Stops the commit watcher.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Publishes committed versions.</summary>
    private readonly Signal<long> _changes = new();

    /// <summary>Serializes writes, because a connection shares its schema and attachments between editors.</summary>
    private readonly SemaphoreSlim _writes = new(1, 1);

    /// <summary>Commit watcher.</summary>
    private readonly Task _watching;

    /// <summary>Initializes a new instance of the <see cref="NativeSession"/> class.</summary>
    /// <param name="store">Open database owned by the session.</param>
    /// <param name="name">Display name.</param>
    /// <param name="location">Path or description.</param>
    internal NativeSession(NativeStore store, string name, string location)
    {
        _store = store;
        Name = name;
        Location = location;
        _watching = Task.Run(WatchAsync);
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Adapter => "ReactiveDB";

    /// <inheritdoc/>
    public string Location { get; }

    /// <inheritdoc/>
    public bool CanImport => true;

    /// <inheritdoc/>
    public IObservable<long> Changes => _changes;

    /// <inheritdoc/>
    public string StarterSql => "SHOW ALL TABLES;";

    /// <summary>Gets the open file, or null for an in-memory database.</summary>
    internal DatabaseFile? File => _store.File;

    /// <inheritdoc/>
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => parent switch
    {
        null => SchemasAsync(cancellationToken),
        { Kind: CatalogKind.Schema } => RelationsAsync(parent, cancellationToken),
        _ => ColumnsAsync(parent, cancellationToken),
    };

    /// <inheritdoc/>
    public async ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        var statements = SqlScript.Split(sql);
        if (statements.Count == 0)
        {
            return new(null, 0, 0);
        }

        if (SqlScript.Classify(statements[0]) is StatementKind.Transaction)
        {
            return new(null, await WriteAsync(_store.Batch, sql, cancellationToken).ConfigureAwait(false), statements.Count);
        }

        long affected = 0;
        ResultSet? rows = null;
        for (var index = 0; index < statements.Count; index++)
        {
            var statement = statements[index];
            var last = index == statements.Count - 1;
            switch (SqlScript.Classify(statement))
            {
                case StatementKind.Query:
                {
                    rows = last ? Query(statement, cancellationToken) : null;
                    break;
                }

                case StatementKind.Returning:
                {
                    var returned = await WriteAsync(_store.Connection.ExecuteReturningAsync, statement, cancellationToken).ConfigureAwait(false);
                    rows = ResultSet.FromNamed(returned.ToAsyncEnumerable(), cancellationToken);
                    break;
                }

                default:
                {
                    rows = null;
                    affected += await WriteAsync(_store.Connection.ExecuteSqlAsync, statement, cancellationToken).ConfigureAwait(false);
                    break;
                }
            }
        }

        return new(rows, affected, statements.Count);
    }

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation, int limit) => $"SELECT * FROM {QualifiedName(relation)} LIMIT {limit};";

    /// <inheritdoc/>
    public async ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        if (!SqlName.IsSimple(table))
        {
            throw new ArgumentException("Use letters, digits and underscores for the table name.", nameof(table));
        }

        long stored = 0;
        _ = await _store.Write(
            async (transaction, token) =>
            {
                var names = SqlName.SimpleAll(rows.Names);
                var columns = new string[names.Length];
                for (var index = 0; index < columns.Length; index++)
                {
                    columns[index] = $"{names[index]} {TypeNames.For(rows.Types[index])}";
                }

                _ = await transaction.ExecuteSqlAsync($"CREATE TABLE {table} ({string.Join(", ", columns)})", token).ConfigureAwait(false);
                stored = await InsertAsync(transaction, table, rows, progress, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
        return stored;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync().ConfigureAwait(false);
        await _watching.ConfigureAwait(false);
        await _store.Connection.DisposeAsync().ConfigureAwait(false);
        if (_store.File is { } file)
        {
            await file.DisposeAsync().ConfigureAwait(false);
        }

        _writes.Dispose();
        _changes.Dispose();
        _closing.Dispose();
    }

    /// <summary>Creates a multiple-row INSERT template.</summary>
    /// <param name="table">Simple table name.</param>
    /// <param name="types">Column types.</param>
    /// <param name="count">Rows in the template.</param>
    /// <returns>The prepared statement.</returns>
    private static SqlParameterTemplate Template(string table, Type[] types, int count)
    {
        // Byte arrays cannot be bound directly, so their hexadecimal text is decoded by the statement.
        var markers = Array.ConvertAll(types, static type => type == typeof(byte[]) ? "unhex(?)" : "?");
        var row = $"({string.Join(",", markers)})";
        return SqlParameters.Prepare($"INSERT INTO {table} VALUES {string.Join(",", Enumerable.Repeat(row, count))}");
    }

    /// <summary>Stages every row in groups that share one prepared statement.</summary>
    /// <param name="transaction">Open transaction.</param>
    /// <param name="table">Simple table name.</param>
    /// <param name="rows">Typed rows.</param>
    /// <param name="progress">Staged row count.</param>
    /// <param name="cancellationToken">Stops the import.</param>
    /// <returns>The number of staged rows.</returns>
    private static async ValueTask<long> InsertAsync(
        DatabaseTransaction transaction,
        string table,
        RowShape rows,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        var width = rows.Types.Length;
        var capacity = Math.Clamp(InsertValues / width, 1, InsertRows);
        var template = Template(table, rows.Types, capacity);
        var values = new object?[capacity * width];
        var pending = 0;
        long stored = 0;
        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var column = 0; column < width; column++)
            {
                values[(pending * width) + column] = row[column] is byte[] bytes ? Convert.ToHexString(bytes) : row[column];
            }

            pending++;
            if (pending != capacity)
            {
                continue;
            }

            _ = await template.Bind(values).ExecuteAsync(transaction, cancellationToken).ConfigureAwait(false);
            stored += pending;
            pending = 0;
            progress.Report(stored);
        }

        if (pending != 0)
        {
            _ = await Template(table, rows.Types, pending).Bind(values[..(pending * width)]).ExecuteAsync(transaction, cancellationToken).ConfigureAwait(false);
            stored += pending;
            progress.Report(stored);
        }

        return stored;
    }

    /// <summary>Formats a name with the qualification needed from any current schema.</summary>
    /// <param name="relation">Table or view.</param>
    /// <returns>The SQL name.</returns>
    private static string QualifiedName(CatalogItem relation)
    {
        var schema = relation.Schema ?? MainSchema;
        var name = SqlName.IsSimple(relation.Name) ? relation.Name : SqlName.Quote(relation.Name, '"', '"');
        return relation.Database is null && schema is MainSchema && SqlName.IsSimple(relation.Name)
            ? name
            : $"{relation.Database ?? PrimaryCatalog}.{schema}.{name}";
    }

    /// <summary>Reads an ordered text list from a catalog row.</summary>
    /// <param name="value">Stored list.</param>
    /// <returns>Its text elements.</returns>
    private static string[] TextList(object? value) =>
        value is IEnumerable<object?> items ? Array.ConvertAll([.. items], static item => item?.ToString() ?? string.Empty) : [];

    /// <summary>Selects ordinary or file-aware execution.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Lazy rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ResultSet Query(string sql, CancellationToken cancellationToken) => ResultSet.FromNamed(
        FileFunction.IsUsed(sql) ? _store.Files(sql, cancellationToken) : _store.Connection.QuerySql(sql, cancellationToken),
        cancellationToken);

    /// <summary>Runs one write after earlier writes finish.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="write">Database operation.</param>
    /// <param name="sql">Statement or batch.</param>
    /// <param name="cancellationToken">Stops waiting or writing.</param>
    /// <returns>The operation result.</returns>
    private async ValueTask<T> WriteAsync<T>(Func<string, CancellationToken, ValueTask<T>> write, string sql, CancellationToken cancellationToken)
    {
        await _writes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await write(sql, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _writes.Release();
        }
    }

    /// <summary>Publishes commits until the session closes.</summary>
    /// <returns>The watcher.</returns>
    private async Task WatchAsync()
    {
        try
        {
            await foreach (var snapshot in _store.Watch(_closing.Token).ConfigureAwait(false))
            {
                _changes.OnNext(snapshot.Version);
            }
        }
        catch (OperationCanceledException)
        {
            _changes.OnCompleted();
        }
    }

    /// <summary>Lists schemas in the primary and attached catalogs.</summary>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Schema entries.</returns>
    private async IAsyncEnumerable<CatalogItem> SchemasAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string?[] catalogs = [null, .. _store.Connection.AttachedDatabases];
        foreach (var catalog in catalogs)
        {
            var sql = $"SHOW SCHEMAS FROM {catalog ?? PrimaryCatalog}";
            await foreach (var row in _store.Connection.QuerySql(sql, cancellationToken).ConfigureAwait(false))
            {
                if (row["schema_name"] is not string name || name is "information_schema")
                {
                    continue;
                }

                yield return new(CatalogKind.Schema, name, name, catalog, catalog);
            }
        }
    }

    /// <summary>Lists tables and views in a schema.</summary>
    /// <param name="parent">Schema entry.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Relation entries.</returns>
    private async IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogItem parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var views = new HashSet<string>(StringComparer.Ordinal);
        const string viewSql = "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type = 'VIEW'";
        await foreach (var row in _store.Connection.QuerySql(viewSql, cancellationToken).ConfigureAwait(false))
        {
            if (parent.Database is null && Equals(row["table_schema"], parent.Name))
            {
                _ = views.Add((string)row["table_name"]!);
            }
        }

        await foreach (var row in CatalogAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            var name = (string)row["name"]!;
            var kind = views.Contains(name) ? CatalogKind.View : CatalogKind.Table;
            yield return new(kind, name, parent.Name, $"{TextList(row["column_names"]).Length} columns", parent.Database);
        }
    }

    /// <summary>Lists the columns of a relation.</summary>
    /// <param name="parent">Relation entry.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Column entries.</returns>
    private async IAsyncEnumerable<CatalogItem> ColumnsAsync(CatalogItem parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in CatalogAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (!Equals(row["name"], parent.Name))
            {
                continue;
            }

            var names = TextList(row["column_names"]);
            var types = TextList(row["column_types"]);
            for (var index = 0; index < names.Length; index++)
            {
                yield return new(CatalogKind.Column, names[index], parent.Schema, index < types.Length ? types[index] : null, parent.Database);
            }
        }
    }

    /// <summary>Reads expanded catalog rows for one schema.</summary>
    /// <param name="scope">Entry in the requested schema.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Matching catalog rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CatalogAsync(CatalogItem scope, CancellationToken cancellationToken) =>
        _store.Connection.QuerySql("SHOW ALL TABLES", cancellationToken)
            .Where(row => Equals(row["schema"], scope.Schema) && Equals(row["database"], scope.Database ?? PrimaryCatalog));
}
