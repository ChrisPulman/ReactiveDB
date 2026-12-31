// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages catalog and table changes for one transaction. Use from one logical writer.</summary>
/// <remarks>Use the transaction only in its write callback. Await operations sequentially before returning; the staging catalog is not thread-safe.</remarks>
[System.Diagnostics.DebuggerDisplay("Base version = {Basis.Version}")]
public sealed partial class DatabaseTransaction : ISqlReturningExecutor, ISqlCatalogKeys
{
    /// <summary>Conditional creation capture.</summary>
    private const string Preserve = "preserve";

    /// <summary>Conditional statement capture.</summary>
    private const string Optional = "optional";

    /// <summary>Locally writable copies indexed by name.</summary>
    private readonly ImmutableDictionary<string, ITableState>.Builder _writes;

    /// <summary>Whether existing tables need a journal change set.</summary>
    private readonly bool _trackChanges;

    /// <summary>Transaction-local index ownership, populated on the first index statement.</summary>
    private Dictionary<string, string>? _owners;

    /// <summary>Entries that have not been replaced or dropped.</summary>
    private ImmutableDictionary<string, ITableState> _originals;

    /// <summary>Initializes a new instance of the <see cref="DatabaseTransaction"/> class.</summary>
    /// <param name="basis">Consistent base version.</param>
    /// <param name="trackChanges">Whether to collect touched primary keys.</param>
    internal DatabaseTransaction(DatabaseSnapshot basis, bool trackChanges)
    {
        _writes = ImmutableDictionary.CreateBuilder<string, ITableState>(basis.Tables.KeyComparer);
        _trackChanges = trackChanges;
        Basis = basis;
        _sequences = basis.Sequences;
        Relations = basis.Relations;
        _originals = basis.Tables;
        _definitions = basis.Definitions;
    }

    /// <summary>Gets the immutable state preceding all staged operations.</summary>
    public DatabaseSnapshot Basis { get; }

    /// <summary>Gets the UTC instant shared by all SQL statements in this transaction.</summary>
    internal SqlTransactionContext Started { get; private set; } = new();

    /// <summary>Gets the staging handles with their transaction-local change sets.</summary>
    internal IReadOnlyDictionary<string, ITableState> Writes => _writes;

    /// <summary>Gets or sets the dependency indexes for the current staged version.</summary>
    internal ImmutableArray<SqlRelation> Relations { get; set; }

    /// <summary>Creates a new table in this transaction.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Immutable row type.</typeparam>
    /// <param name="definition">Table name and primary key extractor.</param>
    /// <returns>The writable table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The name already exists.</exception>
    public Table<TKey, TRow> Create<TKey, TRow>(TableDefinition<TKey, TRow> definition)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        var name = definition.Name;
        var table = new Table<TKey, TRow>(definition);
        if (_originals.ContainsKey(name) || !_writes.TryAdd(name, table))
        {
            throw new InvalidOperationException("Table already exists.");
        }

        return table;
    }

    /// <summary>Opens the transaction's writable table, including earlier staged changes.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Stored row type.</typeparam>
    /// <param name="definition">Existing table identifier.</param>
    /// <returns>The transaction-local table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is null.</exception>
    /// <exception cref="KeyNotFoundException">No table matches the name.</exception>
    /// <exception cref="InvalidCastException">The table has a different key or row type.</exception>
    public Table<TKey, TRow> Open<TKey, TRow>(TableDefinition<TKey, TRow> definition)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        return (Table<TKey, TRow>)Writable(definition.Name);
    }

    /// <summary>Removes an existing table from this transaction.</summary>
    /// <param name="name">Table identifier.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="KeyNotFoundException">No table has this name.</exception>
    /// <exception cref="InvalidOperationException">Another table references the target.</exception>
    public void Drop(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = Contains(name) || SqlQuotedNames.IsEncoded(name) ? name : SqlQuotedNames.Encode(name);
        Relations = SqlRelations.Remove(Relations, name);
        if (!_writes.Remove(name) && !_originals.ContainsKey(name))
        {
            throw SqlMissingTable.Create(name);
        }

        _owners = null;
        _originals = _originals.Remove(name);
        RemoveSecurityRelation(name);
    }

    /// <summary>Stages one SQL mutation without committing the enclosing transaction.</summary>
    /// <param name="sql">One table, view, index or row mutation.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Affected row count, or zero for a dropped table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken) =>
        ExecuteCoreAsync(sql, null, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        var output = new List<IReadOnlyDictionary<string, object?>>();
        _ = await ExecuteCoreAsync(sql, output, cancellationToken).ConfigureAwait(false);
        return output;
    }

    /// <summary>Resolves SELECT against the transaction's current staged tables.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Rows at the time this query was created.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, CancellationToken cancellationToken)
    {
        var original = sql;
        try
        {
            sql = SqlComments.Prepare(sql, cancellationToken);
            using var budget = new SqlStatementLimits.Scope(Basis.RandomState.Limits);
            var rows = SqlSession.IsExecute(sql)
                ? Basis.Session.Execute(sql, cancellationToken).Query(this, cancellationToken)
                : SqlQueryScope.Apply(sql, BindSql(sql, cancellationToken).Rows, Basis.Extensions, cancellationToken);
            return new SqlDiagnosticRows(original, budget.Capture(rows, cancellationToken));
        }
        catch (Exception error)
        {
            SqlDiagnostic.Attach(error, original);
            throw;
        }
    }

    /// <summary>Validates the requested result shape before applying a mutation.</summary>
    /// <param name="sql">Statement to execute.</param>
    /// <param name="output">Destination for an explicit RETURNING projection.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Affected row count.</returns>
    /// <exception cref="FormatException">Statement and result type disagree.</exception>
    internal ValueTask<long> ExecuteStatementAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken cancellationToken) =>
        _definitions.Types.IsEmpty && !SqlNamedType.Active
            ? ExecuteBoundStatementAsync(sql, output, cancellationToken)
            : ExecuteTypedStatementAsync(sql, output, cancellationToken);

    /// <summary>Dispatches a table, view or index operation.</summary>
    /// <param name="command">Parsed statement.</param>
    /// <param name="name">Target name.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="cancellationToken">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    internal ValueTask<long> Dispatch(Match command, string name, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken cancellationToken)
    {
        if (command.Groups["view"].Success)
        {
            return ChangeViewAsync(name, command.Groups, cancellationToken);
        }

        if (command.Groups["alter"].Success)
        {
            return !command.Groups[Optional].Success || Contains(name)
                ? AlterAsync(name, command.Groups["alter"].Value, cancellationToken)
                : new(0L);
        }

        if (command.Groups["index"].Success)
        {
            ChangeIndex(command.Groups, name, cancellationToken);
            return new(0L);
        }

        if (command.Groups["drop"].Success)
        {
            if (!command.Groups[Optional].Success || Contains(name))
            {
                RequireTable(name);
                DropRelation(name, command.Groups["cascade"].Success, cancellationToken);
            }

            return new(0L);
        }

        AuthorizeMutation(command, name);
        return ExecuteMutationAsync(command, name, null, output, cancellationToken);
    }

    /// <summary>Records the end of this transaction in the log of its database handle.</summary>
    /// <param name="committed">Whether the transaction was published.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Finish(bool committed) => Basis.RandomState.ActiveLog?.Finished(Started, committed);

    /// <summary>Looks up a referenced SQL table including staged changes.</summary>
    /// <param name="name">Parent table name.</param>
    /// <returns>Current parent version.</returns>
    /// <exception cref="FormatException">No matching SQL table.</exception>
    internal SqlTable Parent(string name)
    {
        if (!_writes.TryGetValue(name, out var table))
        {
            _ = _originals.TryGetValue(name, out table);
        }

        return table as SqlTable ?? throw new FormatException($"Expected a referenced SQL table '{SqlSchemaNames.Display(name)}'.");
    }

    /// <summary>Determines whether a write needs referential validation.</summary>
    /// <param name="name">Changed table.</param>
    /// <returns>Whether any relation involves this table.</returns>
    internal bool Related(ReadOnlySpan<char> name)
    {
        foreach (var relation in Relations)
        {
            if (name.Equals(relation.Child, StringComparison.OrdinalIgnoreCase) || name.Equals(relation.Parent, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Captures a query schema even when the input is empty.</summary>
    /// <param name="sql">Source query.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="positional">Whether this projection is consumed by position.</param>
    /// <returns>Bound source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlResult BindSql(string sql, CancellationToken token, bool positional = false)
    {
        using var types = SqlNamedType.Enter(_definitions);
        sql = SqlNameBinder.Bind(sql, NameScope());
        var capture = SqlPermissionContext.Current is null ? Basis.Extensions?.CaptureStatement() : null;
        return SqlSequenceQuery.Evaluate(sql, Sequences, this, token) is { } row
            ? SqlSequenceQuery.Result(row)
            : CatalogQuery.Execute(
                sql,
                new(CaptureSource(capture), 0, Started, Basis.RandomState, capture?.Bindings),
                token,
                SqlSequenceBindings.Bind(sql, Sequences, this, Basis.RandomState),
                positional);
    }

    /// <summary>Creates a query binder for one mutation.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Statement-local bindings.</returns>
    internal SqlScope WriteScope(string sql, CancellationToken token)
    {
        var capture = SqlPermissionContext.Current is null ? Basis.Extensions?.CaptureStatement() : null;
        var resolve = CaptureSource(capture);
        var bindings = capture?.Bindings;
        return new(
            sql,
            statement => CatalogQuery.Bind(statement, new(resolve, 0, Started, Basis.RandomState, bindings), token),
            SqlSequenceBindings.Bind(sql, Sequences, this, Basis.RandomState),
            SqlClock.Bind(sql, Started),
            token,
            bindings,
            (false, (statement, queries) => CatalogQuery.ProjectTable(statement, resolve, queries, token)));
    }

    /// <summary>Detaches staged tables so escaped handles cannot mutate committed data.</summary>
    /// <returns>A complete candidate snapshot.</returns>
    internal DatabaseSnapshot Freeze()
    {
        var catalog = _originals.ToBuilder();
        foreach (var pair in _writes)
        {
            catalog[pair.Key] = pair.Value.Fork(false);
        }

        var tables = catalog.ToImmutable();
        var temporary = HasTemporary() && FindTemporary(tables);
        return new(Basis.Version + 1, tables, _trackChanges ? Guid.NewGuid() : Guid.Empty, Basis.RandomState)
        {
            Relations = Relations,
            Sequences = Sequences,
            Extensions = Basis.Extensions,
            Definitions = _definitions.HasTemporary == temporary ? _definitions : _definitions with { HasTemporary = temporary },
        };
    }

    /// <summary>Checks both staged and unchanged catalog names.</summary>
    /// <param name="name">Table identifier.</param>
    /// <returns>Whether the table exists.</returns>
    internal bool Contains(string name) => _writes.ContainsKey(name) || _originals.ContainsKey(name);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    bool ISqlCatalogKeys.Contains(string key) => Contains(key);

    /// <summary>Supplies statement cancellation to scalar functions inside a row mutation.</summary>
    /// <param name="command">Parsed mutation.</param>
    /// <param name="name">Target name.</param>
    /// <param name="scope">Optional statement-local definitions.</param>
    /// <param name="output">Projected rows.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected rows.</returns>
    private async ValueTask<long> ExecuteMutationAsync(Match command, string name, SqlScope? scope, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token)
    {
        var previous = SqlQueryScope.EnterMutation(token);
        try
        {
            return await Writable(name).ExecuteAsync(command, new(this, scope), output, token).ConfigureAwait(false);
        }
        finally
        {
            SqlQueryScope.Restore(previous);
        }
    }

    /// <summary>Keeps the named types of the catalog visible until the statement completes.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="output">Returning rows.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Affected row count.</returns>
    private async ValueTask<long> ExecuteTypedStatementAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken cancellationToken)
    {
        using var types = SqlNamedType.Enter(_definitions);
        return await ExecuteBoundStatementAsync(sql, output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dispatches a statement under the captured catalog.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="output">Returning rows.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Affected row count.</returns>
    /// <exception cref="FormatException">The statement cannot return rows.</exception>
    private ValueTask<long> ExecuteBoundStatementAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var permissions = SqlPermissionContext.Current;
        var fullText = permissions is null && sql.Contains("_fts_index", StringComparison.OrdinalIgnoreCase) ? SqlFtsCommand.Parse(SqlComments.Normalize(sql)) : null;
        if (fullText is not null)
        {
            if (output is not null)
            {
                throw new FormatException("Full-text index statements do not return rows.");
            }

            ChangeFullText(fullText, cancellationToken);
            return new(0L);
        }

        if (TryDefineSecurityStatement(sql, permissions))
        {
            return new(0L);
        }

        sql = BindSecurityMutation(sql, permissions);

        if (sql.AsSpan().TrimStart().StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
        {
            return ExecuteWithAsync(sql, output, cancellationToken);
        }

        return output is not null && SqlSequenceQuery.IsSelection(sql)
            ? CollectSequenceAsync(sql, output, cancellationToken)
            : ExecuteCommandAsync(sql, output, cancellationToken);
    }

    /// <summary>Captures virtual relation contents before returning a query stream.</summary>
    /// <param name="capture">Atomic statement state.</param>
    /// <returns>Statement-local resolver.</returns>
    private Func<string, ISqlSource> CaptureSource(ExtensionStatementCapture? capture) =>
        SqlPermissionContext.Current is { } permissions
            ? name => permissions.Resolve(name, _originals.SetItems(_writes), _definitions)
            : name => SqlExtensionObjects.Resolve(name, capture, _definitions) ?? ResolveSource(name);

    /// <summary>Resolves a staged table or built-in metadata relation.</summary>
    /// <param name="name">SQL input identifier.</param>
    /// <returns>Staged source.</returns>
    private ISqlSource ResolveSource(string name) => name.Contains('.') && Find(SqlQuotedNames.Encode(name)) is null
        ? new SqlInformation(name, _originals.SetItems(_writes), Sequences, _definitions) { StoragePath = Basis.Extensions?.Storage, StorageSearchPath = SearchPath }
        : Resolve(name);

    /// <summary>Resolves the latest staged entry or the original snapshot.</summary>
    /// <param name="name">Catalog name.</param>
    /// <returns>Current table or view.</returns>
    private ITableState Resolve(string name) => Find(name) ?? Find(SqlQuotedNames.DecodeKey(name)) ?? Find(SqlQuotedNames.Encode(name)) ?? throw SqlMissingTable.Create(name);

    /// <summary>Finds a staged or committed relation by its exact catalog key.</summary>
    /// <param name="name">The catalog key.</param>
    /// <returns>The relation, or null.</returns>
    private ITableState? Find(string name) => _writes.TryGetValue(name, out var staged) ? staged : _originals.GetValueOrDefault(name);

    /// <summary>Prevents table commands from overwriting views.</summary>
    /// <param name="name">Existing name.</param>
    /// <exception cref="InvalidOperationException">Entry is a view.</exception>
    private void RequireTable(string name)
    {
        if (Resolve(name) is SqlView)
        {
            throw new InvalidOperationException($"'{SqlSchemaNames.Display(name)}' is a view.");
        }
    }

    /// <summary>Validates a view change before updating the staged namespace.</summary>
    /// <param name="name">View identifier.</param>
    /// <param name="groups">Parsed options.</param>
    /// <param name="token">Binding cancellation.</param>
    /// <returns>Zero affected data rows.</returns>
    /// <exception cref="InvalidOperationException">Wrong object kind or duplicate destination.</exception>
    /// <exception cref="KeyNotFoundException">View does not exist.</exception>
    private async ValueTask<long> ChangeViewAsync(string name, GroupCollection groups, CancellationToken token)
    {
        var current = Contains(name) ? Resolve(name) : null;
        if (current is not null and not SqlView)
        {
            throw new InvalidOperationException($"'{SqlSchemaNames.Display(name)}' is a table.");
        }

        if (groups["create"].Success)
        {
            await CreateViewAsync(name, current is not null, groups, token).ConfigureAwait(false);
            return 0L;
        }

        if (current is null)
        {
            if (!groups[Optional].Success)
            {
                throw SqlMissingTable.Create(name);
            }

            return 0L;
        }

        var destination = groups["destination"];
        if (destination.Success)
        {
            if (Contains(destination.Value))
            {
                throw new InvalidOperationException("View destination already exists.");
            }

            _writes.Add(destination.Value, current);
            RenameSecurityView(name, destination.Value);
            Drop(name);
        }
        else
        {
            DropRelation(name, groups["cascade"].Success, token);
        }

        return 0L;
    }

    /// <summary>Resolves the definition against the staged catalog, rejecting cycles.</summary>
    /// <param name="name">Target name.</param>
    /// <param name="exists">Whether a view already exists.</param>
    /// <param name="groups">Statement captures.</param>
    /// <param name="token">Binding cancellation.</param>
    /// <returns>Creation completion.</returns>
    /// <exception cref="FormatException">Conflicting options or a recursive dependency.</exception>
    /// <exception cref="InvalidOperationException">Duplicate name.</exception>
    private async ValueTask CreateViewAsync(string name, bool exists, GroupCollection groups, CancellationToken token)
    {
        var replace = groups["replace"].Success;
        var preserve = groups[Preserve].Success;
        if (replace && preserve)
        {
            throw new FormatException("Cannot combine OR REPLACE with IF NOT EXISTS.");
        }

        if (exists && !replace)
        {
            if (preserve)
            {
                return;
            }

            throw new InvalidOperationException("View already exists.");
        }

        var capture = Basis.Extensions?.CaptureStatement();
        var resolve = CaptureSource(capture);
        var view = await SqlView.CreateAsync(groups["query"].Value, groups["labels"].Value, Lookup, token, capture?.Bindings).ConfigureAwait(false);
        var security = _definitions.Security.Remove(SqlSecurityObjectKind.View, name);
        security = groups["viewSecurity"].Value.Equals("DEFINER", StringComparison.OrdinalIgnoreCase)
            ? security.WithOwnerView(name, SearchPath)
            : security.WithoutOwnerView(name);
        _writes[name] = view;
        if (!ReferenceEquals(_definitions.Security, security))
        {
            _definitions = _definitions with { Security = security };
        }

        ISqlSource Lookup(string source) => name.Equals(source, StringComparison.OrdinalIgnoreCase)
            ? throw new FormatException("A view cannot reference itself.")
            : resolve(source);
    }

    /// <summary>Handles transfers and table creation before matching other write commands.</summary>
    /// <param name="sql">Name-bound statement.</param>
    /// <param name="output">Optional result projection.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Affected rows.</returns>
    private ValueTask<long> ExecuteCommandAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken cancellationToken)
    {
        var normalized = SqlComments.Normalize(sql);
        if (SqlTransfer.Owns(normalized))
        {
            return TransferAsync(normalized, output, cancellationToken);
        }

        if (output is null && SqlCreateTable.TryRead(normalized, out var creation))
        {
            return CreateAsync(creation, cancellationToken);
        }

        if (output is null && SqlMethodStatement.Parse(normalized) is { } method)
        {
            ChangeMethod(method, cancellationToken);
            return new(0L);
        }

        var command = SqlCommand.Parse(sql, output is not null);
        var name = command.Groups[SqlCommand.TableGroup].Value;
        if (command.Groups["sequence"].Success)
        {
            ChangeSequence(name, command.Groups);
            return new(0L);
        }

        return Dispatch(command, name, output, cancellationToken);
    }

    /// <summary>Builds the replacement before making it visible, including for self-referencing queries.</summary>
    /// <param name="creation">Parsed destination, creation mode and source.</param>
    /// <param name="token">Cancellation before staging.</param>
    /// <returns>Number of rows copied.</returns>
    /// <exception cref="FormatException">Conflicting creation modes.</exception>
    /// <exception cref="InvalidOperationException">An existing table would be overwritten.</exception>
    private async ValueTask<long> CreateAsync(SqlCreateTable creation, CancellationToken token)
    {
        var name = creation.Name;
        var preserve = creation.Preserve;
        var replace = creation.Replace;
        if (preserve && replace)
        {
            throw new FormatException("Cannot combine OR REPLACE with IF NOT EXISTS.");
        }

        if (Contains(name))
        {
            RequireTable(name);
            if (!replace)
            {
                return preserve ? 0L : throw new InvalidOperationException("Table already exists.");
            }
        }

        var table = creation.IsQuery
            ? await SqlTableSource.CopyAsync(BindSql(creation.Source, token), token).ConfigureAwait(false)
            : new SqlTable(creation.Source);
        token.ThrowIfCancellationRequested();
        ValidateDefaults(table);
        Relations = SqlRelations.Create(this, name, table);
        RemoveSecurityRelation(name);
        _owners = null;
        _writes[name] = table;
        return table.Data.Current.Rows.Count;
    }

    /// <summary>Validates a complete schema change before publishing any altered table.</summary>
    /// <param name="name">Current table name.</param>
    /// <param name="action">Alteration clause.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>The schema statement's affected row count.</returns>
    private async ValueTask<long> AlterAsync(string name, string action, CancellationToken token)
    {
        var edit = new SqlAlter(name, action, this);
        var changes = edit.Prepare(this, token);
        if (changes.Count == 0)
        {
            return 0L;
        }

        ValidateDefaults(changes[edit.Destination]);
        var removedViews = await PrepareColumnViewsAsync(edit, changes[edit.Destination], token).ConfigureAwait(false);
        var relations = Relations;
        if (Related(name) || changes[edit.Destination].Layout.References.Length != 0)
        {
            var catalog = _originals.SetItems(_writes).Remove(name);
            foreach (var pair in changes)
            {
                catalog = catalog.SetItem(pair.Key, pair.Value);
            }

            relations = (await SqlRelations.RestoreAsync(new(Basis.Version, catalog), token).ConfigureAwait(false)).Relations;
        }

        token.ThrowIfCancellationRequested();
        if (!_definitions.Security.IsEmpty && !name.Equals(edit.Destination, StringComparison.OrdinalIgnoreCase))
        {
            _definitions = _definitions with { Security = _definitions.Security.Rename(SqlSecurityObjectKind.Table, name, edit.Destination) };
        }

        _originals = _originals.Remove(name);
        _ = _writes.Remove(name);
        foreach (var pair in changes)
        {
            _writes[pair.Key] = pair.Value;
        }

        Relations = relations;
        foreach (var view in removedViews)
        {
            Drop(view);
        }

        _owners = null;
        return 0L;
    }

    /// <summary>Resolves standalone index names across staged and unchanged tables.</summary>
    /// <returns>Case-insensitive index ownership map.</returns>
    private Dictionary<string, string> Owners()
    {
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in _originals)
        {
            if (!_writes.ContainsKey(pair.Key) && pair.Value is SqlTable original)
            {
                original.Register(owners, pair.Key);
            }
        }

        foreach (var pair in _writes)
        {
            if (pair.Value is SqlTable staged)
            {
                staged.Register(owners, pair.Key);
            }
        }

        return owners;
    }

    /// <summary>Creates or drops an index on a private table version.</summary>
    /// <param name="groups">Parsed statement.</param>
    /// <param name="name">Destination table for creation.</param>
    /// <param name="token">Build cancellation.</param>
    /// <exception cref="KeyNotFoundException">Missing index.</exception>
    /// <exception cref="InvalidOperationException">Duplicate name.</exception>
    /// <exception cref="FormatException">Unsupported table.</exception>
    private void ChangeIndex(GroupCollection groups, string name, CancellationToken token)
    {
        var index = groups["index"].Value;
        var owners = _owners ??= Owners();
        if (name.Length == 0)
        {
            if (owners.TryGetValue(index, out var owner))
            {
                ((SqlTable)Writable(owner)).DropIndex(index);
                _ = owners.Remove(index);
            }
            else if (!groups[Optional].Success)
            {
                throw new KeyNotFoundException($"Unknown index '{SqlSchemaNames.Display(index)}'.");
            }

            return;
        }

        if (owners.ContainsKey(index))
        {
            if (groups[Preserve].Success)
            {
                return;
            }

            throw new InvalidOperationException($"Index '{SqlSchemaNames.Display(index)}' already exists.");
        }

        var destination = Writable(name) as SqlTable ?? throw new FormatException("Indexes require a SQL-created table.");
        destination.AddIndex(index, groups["fields"].Value.Split(',', StringSplitOptions.TrimEntries), groups["unique"].Success, token, SqlIndexGuard.Parse(groups));
        owners.Add(index, name);
    }

    /// <summary>Stages a full-text index definition on a private table version.</summary>
    /// <param name="command">Parsed create or drop operation.</param>
    /// <param name="token">Validation cancellation.</param>
    /// <exception cref="FormatException">The named relation is not a SQL table.</exception>
    /// <exception cref="InvalidOperationException">An index already exists without overwrite.</exception>
    /// <exception cref="KeyNotFoundException">The requested index does not exist.</exception>
    private void ChangeFullText(SqlFtsCommand command, CancellationToken token)
    {
        var current = Parent(command.Table);
        if (command.Definition is null)
        {
            if (current.FullText is null)
            {
                throw new KeyNotFoundException($"Full-text index for '{SqlSchemaNames.Display(command.Table)}' does not exist.");
            }
        }
        else if (current.FullText is not null && !command.Overwrite)
        {
            throw new InvalidOperationException($"Full-text index for '{SqlSchemaNames.Display(command.Table)}' already exists.");
        }

        token.ThrowIfCancellationRequested();
        var definition = command.StopwordTable is { } source
            ? command.Definition! with { Stopwords = FullTextStopwords.Capture(Parent(source), token) }
            : command.Definition;
        ((SqlTable)Writable(command.Table)).SetFullText(definition, token);
    }

    /// <summary>Opens a private copy on the first typed or SQL write.</summary>
    /// <param name="name">Catalog name.</param>
    /// <returns>The shared staging handle.</returns>
    private ITableState Writable(string name)
    {
        if (_writes.TryGetValue(name, out var existing))
        {
            return existing;
        }

        var table = (_originals.GetValueOrDefault(name) ?? throw SqlMissingTable.Create(name)).Fork(_trackChanges);
        _writes.Add(name, table);
        return table;
    }
}
