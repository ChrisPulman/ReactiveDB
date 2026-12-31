// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Captures all table indexes at one commit boundary.</summary>
[System.Diagnostics.DebuggerDisplay("Version = {Version}, Count = {Tables.Count}")]
public sealed class DatabaseSnapshot : ISqlCatalogKeys
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseSnapshot"/> class.</summary>
    /// <param name="version">Commit sequence.</param>
    /// <param name="tables">Private catalog entries.</param>
    /// <param name="commitId">Durable commit identity.</param>
    /// <param name="randomState">Existing connection random owner.</param>
    internal DatabaseSnapshot(long version, ImmutableDictionary<string, ITableState> tables, Guid commitId = default, SqlConnectionRandom? randomState = null)
    {
        Version = version;
        Tables = tables;
        CommitId = commitId;
        RandomState = randomState ?? new();
    }

    /// <summary>Gets the database commit number.</summary>
    public long Version { get; }

    /// <summary>Gets table and view names in unspecified order. Names outside <c>main</c> are schema-qualified.</summary>
    public IEnumerable<string> Names
    {
        get
        {
            foreach (var key in Tables.Keys)
            {
                yield return SqlSchemaNames.Display(key);
            }
        }
    }

    /// <summary>Gets the names of committed sequences.</summary>
    public IEnumerable<string> SequenceNames => Sequences.Keys;

    /// <summary>Gets the connection random stream shared across catalog versions.</summary>
    internal SqlConnectionRandom RandomState { get; }

    /// <summary>Gets the database-owned extension activation scope.</summary>
    internal DatabaseExtensions? Extensions { get; init; }

    /// <summary>Gets the committed sequence state.</summary>
    internal ImmutableDictionary<string, SqlSequence> Sequences { get; init; } = SqlSequence.Empty;

    /// <summary>Gets the persistent user schemas and macros.</summary>
    internal SqlDefinitions Definitions { get; init; } = SqlDefinitions.Empty;

    /// <summary>Gets the name resolution settings of the owning handle.</summary>
    internal SqlSession Session => RandomState.Session;

    /// <summary>Gets the search path without creating settings for a handle that never changed them.</summary>
    internal string[] SearchPath => RandomState.SearchPath;

    /// <summary>Gets a value indicating whether the catalog holds a temporary relation.</summary>
    internal bool HasTemporary => Definitions.HasTemporary;

    /// <summary>Gets the immutable reference counts shared across transaction versions.</summary>
    internal ImmutableArray<SqlRelation> Relations { get; init; } = [];

    /// <summary>Gets the durable commit identity, preserved across compaction.</summary>
    internal Guid CommitId { get; }

    /// <summary>Gets the private catalog index.</summary>
    internal ImmutableDictionary<string, ITableState> Tables { get; }

    /// <summary>Gets the asynchronous notification for a later commit.</summary>
    internal TaskCompletionSource Changed { get; init; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Reads an object of an active extension.</summary>
    /// <param name="extensionName">Owning extension.</param>
    /// <param name="objectName">Object name.</param>
    /// <returns>The object at this version, or null.</returns>
    /// <exception cref="ExtensionException">The extension is missing, not active, stores no objects or is older than the object.</exception>
    /// <remarks>The relation <c>information_schema.extension_objects</c> lists all objects, also when their extension is missing.</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ExtensionObject? ReadExtensionObject(string extensionName, string objectName) =>
        ExtensionObjectStore.Find(Definitions, extensionName, objectName, ExtensionObjectStore.Require(Extensions, extensionName));

    /// <summary>Resolves the source table in this snapshot.</summary>
    /// <param name="sql">SQL SELECT statement.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return RandomState.ActiveLog is { } log && !sql.Contains("reactivedb_log", StringComparison.OrdinalIgnoreCase)
            ? ObserveQuery(log, sql, cancellationToken)
            : SqlPointProjection.Reuse(this, sql, cancellationToken) ?? BindQuery(sql, cancellationToken);
    }

    /// <summary>Grants the owning session access to a dedicated diagnostic directory. SQL cannot select a directory.</summary>
    /// <param name="directory">Host-selected directory for rotating log files.</param>
    public void SetLogDirectory(string directory) => Session.Log.Directory = Path.GetFullPath(directory);

    /// <summary>Opens an independent copy sharing the immutable index. Writes to this copy are local.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Stored row type.</typeparam>
    /// <param name="definition">Case-insensitive table identifier.</param>
    /// <returns>A detached table pinned to this snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is null.</exception>
    /// <exception cref="KeyNotFoundException">No table matches the name.</exception>
    /// <exception cref="InvalidCastException">The table has a different key or row type.</exception>
    public Table<TKey, TRow> Open<TKey, TRow>(TableDefinition<TKey, TRow> definition)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        return (Table<TKey, TRow>)Tables[definition.Name].Fork(false);
    }

    /// <summary>Applies a USE, SET or RESET statement to the owning handle.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether the statement was a session setting.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool TryApplySession(string sql) => Session.TryApply(sql, Definitions);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    bool ISqlCatalogKeys.Contains(string key) => Tables.ContainsKey(key);

    /// <summary>Resolves a built-in metadata relation or stored table.</summary>
    /// <param name="name">SQL source identifier.</param>
    /// <returns>Snapshot source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ISqlSource ResolveSource(string name) => ResolveSource(name, null);

    /// <summary>Binds against a resolver that enforces privileges before returning sources.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="permissions">Captured policy.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Authorized query rows.</returns>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAuthorized(string sql, SqlPermissionContext permissions, CancellationToken token)
    {
        using var budget = new SqlStatementLimits.Scope(RandomState.Limits);
        using var types = SqlNamedType.Enter(Definitions);
        sql = SqlNameBinder.Bind(sql, new(Definitions, permissions.Path, this, false));
        SqlSecuritySql.CheckQuery(sql, permissions);
        var result = CatalogQuery.Execute(sql, new(name => permissions.Resolve(name, Tables, Definitions), 0, Random: RandomState), token);
        return budget.Capture(CaptureTypes(result.Rows), token);
    }

    /// <summary>Captures a query over connection-local attachments.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="route">Statement catalog bindings.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Captured query rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryAttached(string sql, SqlAttachmentRoute route, CancellationToken token)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, token);
            using var budget = new SqlStatementLimits.Scope(RandomState.Limits);
            if (SqlSession.IsExecute(sql))
            {
                return budget.Capture(Session.Execute(sql, token).QueryCore((statement, cancellation) => QueryAttached(statement, route, cancellation), token), token);
            }

            var rows = SqlPointProjection.BindQualified(route, sql, token) ?? QuerySqlCore(sql, token, route);
            return SqlPointProjection.WithDiagnostics(original, budget.Capture(SqlQueryScope.Apply(sql, rows, Extensions, token, route), token));
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original);
            throw;
        }
    }

    /// <summary>Expands macros and binds relation names.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>The text that the engine evaluates.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string BindNames(string sql) => SqlNameBinder.Bind(sql, new(Definitions, SearchPath, this, HasTemporary));

    /// <summary>Binds an enumeration-local registry alongside the captured database catalog.</summary>
    /// <param name="sql">Rewritten query.</param>
    /// <param name="sources">Private local file scans.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Rows evaluated under the snapshot's statement limits.</returns>
    internal IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryFileSources(string sql, Dictionary<string, ISqlSource> sources, CancellationToken token)
    {
        using var budget = new SqlStatementLimits.Scope(RandomState.Limits);
        sql = BindNames(sql);
        var capture = Extensions?.CaptureStatement();
        var catalog = CaptureSource(capture);
        var result = CatalogQuery.Execute(
            sql,
            new(name => sources.TryGetValue(name, out var file) ? file : catalog(name), 0, Random: RandomState, Bindings: capture?.Bindings),
            token,
            SqlSequenceBindings.Bind(sql, Sequences, null, RandomState));
        return new SqlDiagnosticRows(sql, budget.Capture(SqlQueryScope.Apply(sql, result.Rows, Extensions, token), token));
    }

    /// <summary>Finds a table or view by its catalog key, its written name or its encoded name.</summary>
    /// <param name="name">The requested name.</param>
    /// <returns>The relation.</returns>
    /// <exception cref="KeyNotFoundException">The catalog has no such relation.</exception>
    internal ITableState ResolveTable(string name) =>
        Tables.GetValueOrDefault(name) ?? Tables.GetValueOrDefault(SqlQuotedNames.DecodeKey(name)) ?? Tables.GetValueOrDefault(SqlQuotedNames.Encode(name))
        ?? throw SqlMissingTable.Create(name);

    /// <summary>Creates the uninstrumented query.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="route">Optional catalog bindings.</param>
    /// <param name="context">Optional diagnostic statement identity.</param>
    /// <returns>Query rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySqlCore(
        string sql,
        CancellationToken cancellationToken,
        SqlAttachmentRoute? route = null,
        SqlTransactionContext? context = null)
    {
        if (route?.Discover(sql, cancellationToken) is { } discovery)
        {
            return discovery.Rows;
        }

        using var types = SqlNamedType.Enter(Definitions);
        sql = SqlNameBinder.Bind(sql, new(Definitions, route?.Path ?? SearchPath, this, HasTemporary), route);
        if (SqlPointProjection.Bind(this, sql, cancellationToken) is { } point)
        {
            return point;
        }

        var capture = Extensions?.CaptureStatement();
        var rows = SqlSequenceQuery.Evaluate(sql, Sequences, null, cancellationToken) is { } row
            ? SqlSequenceQuery.Result(row).Rows
            : CatalogQuery.Execute(
                sql,
                new(route is null ? CaptureSource(capture) : route.Wrap(CaptureSource(capture, route)), 0, context, RandomState, capture?.Bindings),
                cancellationToken,
                SqlSequenceBindings.Bind(sql, Sequences, null, RandomState)).Rows;
        return CaptureTypes(rows);
    }

    /// <summary>Wraps streams requiring deferred catalog lookup.</summary>
    /// <param name="rows">Query stream.</param>
    /// <returns>Scoped rows.</returns>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CaptureTypes(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows) =>
        Definitions.Types.IsEmpty ? rows : new SqlNamedRows(rows, Definitions);

    /// <summary>Creates a diagnostic observer only when enabled.</summary>
    /// <param name="log">Session log.</param>
    /// <param name="sql">Statement to observe.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Observed rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ObserveQuery(SqlDiagnosticLog log, string sql, CancellationToken token) =>
        log.Observe(sql, context => BindQuery(sql, token, context), RandomState.Limits, token);

    /// <summary>Applies statement budgets and attaches diagnostics to general query plans.</summary>
    /// <param name="sql">Original SQL.</param>
    /// <param name="cancellationToken">Statement cancellation.</param>
    /// <param name="context">Optional diagnostic statement identity.</param>
    /// <returns>Bound query rows.</returns>
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> BindQuery(string sql, CancellationToken cancellationToken, SqlTransactionContext? context = null)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            using var budget = new SqlStatementLimits.Scope(RandomState.Limits);
            var rows = SqlSession.IsExecute(sql) ? Session.Execute(sql, cancellationToken).Query(this, cancellationToken) : SqlQueryScope.Apply(
                sql,
                QueryMetrics.Enabled ? QueryMetrics.Observe(QuerySqlCore(sql, cancellationToken, context: context), cancellationToken) : QuerySqlCore(sql, cancellationToken, context: context),
                Extensions,
                cancellationToken);
            return SqlPointProjection.WithDiagnostics(original, budget.Capture(rows, cancellationToken));
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original);
            throw;
        }
    }

    /// <summary>Includes the connection's captured bindings when resolving a metadata source.</summary>
    /// <param name="name">SQL source identifier.</param>
    /// <param name="route">Captured connection catalog bindings.</param>
    /// <returns>Snapshot source.</returns>
    private ISqlSource ResolveSource(string name, SqlAttachmentRoute? route) => name.Contains('.') && !Tables.ContainsKey(SqlQuotedNames.Encode(name))
        ? new SqlInformation(name, Tables, Sequences, Definitions) { StoragePath = Extensions?.Storage, StorageRoute = route, StorageSearchPath = SearchPath }
        : ResolveTable(name);

    /// <summary>Resolves virtual relations without adding them to the persisted catalog.</summary>
    /// <param name="capture">Atomic statement state.</param>
    /// <param name="route">Captured connection catalog bindings.</param>
    /// <returns>Queryable source.</returns>
    private Func<string, ISqlSource> CaptureSource(ExtensionStatementCapture? capture, SqlAttachmentRoute? route = null) =>
        name => SqlExtensionObjects.Resolve(name, capture, Definitions) ?? ResolveSource(name, route);
}
