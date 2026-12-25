// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>
/// Tables of several open sources that can be queried together. Rows stay in their sources and are read when a query needs them.
/// Tables that the user creates or loads are kept in memory.
/// </summary>
internal sealed class HubSession : IDataSession
{
    /// <summary>Reads that queries are using, by number.</summary>
    private readonly ConcurrentDictionary<long, HubScan> _scans;

    /// <summary>Allows one change of the selection at a time.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Selected tables. The array is replaced and never changed.</summary>
    private volatile HubTable[] _tables = [];

    /// <summary>Descriptions of the tables, or null before their first use.</summary>
    private ISchemaCatalog? _catalog;

    /// <summary>Changes of rows, or null before the first use.</summary>
    private IRowEditor? _editor;

    /// <summary>Initializes a new instance of the <see cref="HubSession"/> class.</summary>
    /// <param name="name">Display name.</param>
    internal HubSession(string name)
    {
        Name = name;
        var scans = new ConcurrentDictionary<long, HubScan>();
        _scans = scans;
        var store = NativeStore.CreateMemory(HubFunctions.Create(id => FindScan(scans, id)), HubFunctions.ExtensionName);
        Engine = new(store, name, Location);
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Adapter => "Combined sources";

    /// <inheritdoc/>
    public string Location => "In memory. Rows are read from the other open sources";

    /// <inheritdoc/>
    public bool CanImport => true;

    /// <inheritdoc/>
    public IObservable<long> Changes => Engine.Changes;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <inheritdoc/>
    public ISqlDialect Dialect => Engine.Dialect;

    /// <inheritdoc/>
    public ISchemaCatalog Catalog => LazyInitializer.EnsureInitialized(ref _catalog, CreateCatalog);

    /// <inheritdoc/>
    public IRowEditor Editor => LazyInitializer.EnsureInitialized(ref _editor, () => new HubRowEditor(this, Engine.Editor!));

    /// <summary>Gets the database in memory that runs the queries.</summary>
    internal NativeSession Engine { get; }

    /// <summary>Gets the selected tables.</summary>
    internal IReadOnlyList<HubTable> Tables => _tables;

    /// <summary>Gets the names of the tables that exist only here and are lost with this source. Copies of selected tables do not count.</summary>
    internal IReadOnlyList<string> OwnTables
    {
        get
        {
            var names = new List<string>();
            foreach (var name in Engine.Snapshot.Names)
            {
                if (FindAny(name) is null)
                {
                    names.Add(name);
                }
            }

            return names;
        }
    }

    /// <summary>Gets a signal raised on a worker thread with the tables that a finished script has read.</summary>
    internal Signal<IReadOnlyList<HubTable>> Reads { get; } = new();

    /// <summary>Gets a signal raised on a worker thread with all tables after the selection or a copy in memory changed.</summary>
    internal Signal<IReadOnlyList<HubTable>> Updates { get; } = new();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IQueryChannel OpenChannel() => new HubChannel(this, Engine.OpenChannel());

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new HubReader(this);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, CancellationToken cancellationToken) => Catalog.BrowseAsync(parent, cancellationToken);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => Catalog.DescribeAsync(relation, cancellationToken);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => ScriptResult.RunAsync(OpenChannel(), sql, cancellationToken);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string SelectSql(CatalogItem relation) => Engine.SelectSql(relation);

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        CheckFree(table);
        return Engine.ImportAsync(table, rows, progress, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask<long> StoreAsync(StoreRequest request, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        CheckFree(request.Table.Name);
        return Engine.StoreAsync(request, rows, progress, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _tables = [];
        await Engine.DisposeAsync().ConfigureAwait(false);
        Reads.Dispose();
        Updates.Dispose();
        _gate.Dispose();
    }

    /// <summary>Finds a table whose rows are read from its source. A table that is loaded into memory is not found.</summary>
    /// <param name="name">Name in queries.</param>
    /// <returns>The table, or null.</returns>
    internal HubTable? Find(string name) => FindAny(name) is { } table && !IsLoaded(table) ? table : null;

    /// <summary>Lists every table that queries can use.</summary>
    /// <returns>Names with the sources of the rows, which is this session for its own tables.</returns>
    internal IReadOnlyList<(string Name, string Source)> ListTables()
    {
        var tables = new List<(string Name, string Source)>();
        foreach (var table in _tables)
        {
            tables.Add((table.Name, table.Source.Name));
        }

        foreach (var name in OwnTables)
        {
            tables.Add((name, Name));
        }

        return tables;
    }

    /// <summary>Reports whether a table was loaded into memory.</summary>
    /// <param name="table">Selected table.</param>
    /// <returns>Whether queries read the copy in memory.</returns>
    internal bool IsLoaded(HubTable table)
    {
        foreach (var name in Engine.Snapshot.Names)
        {
            if (name.Equals(table.Name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Selects other tables. Editors and tables in memory stay, and tables that were already selected keep their state.</summary>
    /// <param name="choices">Every table of the new selection.</param>
    /// <param name="cancellationToken">Stops reading definitions.</param>
    /// <returns>Completion after the tables can be queried.</returns>
    /// <exception cref="InvalidOperationException">A table has no columns or the name of a table that exists only here.</exception>
    internal async Task SelectAsync(IReadOnlyList<HubChoice> choices, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var tables = new HubTable[choices.Count];
            var own = new HashSet<string>(OwnTables, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < tables.Length; index++)
            {
                var choice = choices[index];
                if (own.Contains(choice.Name))
                {
                    throw new InvalidOperationException($"{Name} already has a table named {choice.Name}. Choose another name.");
                }

                var table = FindSame(choice) ?? new(choice.Name, choice.Source, await choice.Source.DescribeAsync(choice.Item, cancellationToken).ConfigureAwait(false));
                tables[index] = table.Columns.Count != 0 ? table : throw new InvalidOperationException($"{choice.Item.Name} from {choice.Source.Name} has no columns. Leave it out of the selection.");
            }

            foreach (var table in _tables)
            {
                if (Array.IndexOf(tables, table) < 0 && IsLoaded(table))
                {
                    await DropAsync(table, cancellationToken).ConfigureAwait(false);
                }
            }

            await AttachAsync(tables, cancellationToken).ConfigureAwait(false);
            _tables = tables;
            await DetachAsync(tables).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }

        Updates.OnNext(_tables);
    }

    /// <summary>Copies a table into memory, where repeated queries are fast and every statement can use it.</summary>
    /// <param name="table">Selected table.</param>
    /// <param name="progress">Receives the number of rows read.</param>
    /// <param name="cancellationToken">Stops the copy, which then leaves nothing behind.</param>
    /// <returns>Rows in memory.</returns>
    internal async Task<long> LoadAsync(HubTable table, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var scans = BeginScans();
        try
        {
            var result = await Engine.ExecuteAsync($"CREATE TABLE {table.Name} AS {scans.Everything(table, progress)}", cancellationToken).ConfigureAwait(false);
            State.MemoryTrim.Shared.AfterImport(result.Affected, table.Columns.Count);
            Updates.OnNext(_tables);
            return result.Affected;
        }
        finally
        {
            scans.Forget();
        }
    }

    /// <summary>Removes the tables of a source that closes. A copy in memory stays and becomes a table of this session.</summary>
    /// <param name="isGone">Selects the tables.</param>
    /// <returns>The removed tables.</returns>
    internal async Task<IReadOnlyList<HubTable>> ReleaseAsync(Predicate<HubTable> isGone)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        HubTable[] removed;
        try
        {
            removed = Array.FindAll(_tables, isGone);
            if (removed.Length == 0)
            {
                return removed;
            }

            var tables = Array.FindAll(_tables, table => !isGone(table));
            _tables = tables;
            await DetachAsync(tables).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }

        Updates.OnNext(_tables);
        return removed;
    }

    /// <summary>Removes the copy of a table from memory. Queries read its source again.</summary>
    /// <param name="table">Selected table.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion after the copy is removed.</returns>
    internal async Task UnloadAsync(HubTable table, CancellationToken cancellationToken)
    {
        await DropAsync(table, cancellationToken).ConfigureAwait(false);
        Updates.OnNext(_tables);
    }

    /// <summary>Starts to collect the reads of a script.</summary>
    /// <returns>An empty collection.</returns>
    internal HubScans BeginScans() => new(this, _scans);

    /// <summary>Tells the interface which tables a script has read.</summary>
    /// <param name="tables">Tables with their new row counts.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Report(IReadOnlyList<HubTable> tables) => Reads.OnNext(tables);

    /// <summary>Finds an active read.</summary>
    /// <param name="scans">Active reads.</param>
    /// <param name="id">Number of the read.</param>
    /// <returns>The read.</returns>
    /// <exception cref="InvalidOperationException">The statement that started the read has ended.</exception>
    private static HubScan FindScan(ConcurrentDictionary<long, HubScan> scans, long id) =>
        scans.GetValueOrDefault(id) ?? throw new InvalidOperationException("The rows of a combined table can only be read by the statement that names it. Run that statement again.");

    /// <summary>Creates the descriptions of the tables.</summary>
    /// <returns>The descriptions.</returns>
    private SchemaCatalog CreateCatalog() => new(new HubCatalog(this, new NativeCatalog(() => [CatalogDatabase.From(null, false, Engine.Snapshot)])));

    /// <summary>Requires a name for a new table that no selected table has.</summary>
    /// <param name="name">Name.</param>
    /// <exception cref="InvalidOperationException">The name is taken.</exception>
    private void CheckFree(string name)
    {
        if (Find(name) is { } table)
        {
            throw new InvalidOperationException($"{table.Name} is the name of a table from {table.Source.Name}. Choose another name.");
        }
    }

    /// <summary>Finds a selected table.</summary>
    /// <param name="name">Name in queries.</param>
    /// <returns>The table, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private HubTable? FindAny(string name) => Array.Find(_tables, table => table.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds a table that was already selected under the same name.</summary>
    /// <param name="choice">Choice.</param>
    /// <returns>The table, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private HubTable? FindSame(HubChoice choice) =>
        Array.Find(_tables, table => table.Name == choice.Name && choice.IsSameTable(new(table.Source, table.Origin.Item, table.Name)));

    /// <summary>Removes the copy of a table from memory.</summary>
    /// <param name="table">Selected table.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion after the copy is removed.</returns>
    private async Task DropAsync(HubTable table, CancellationToken cancellationToken) =>
        _ = await Engine.ExecuteAsync(SqlDialects.Native.Drop(new(CatalogKind.Table, table.Name, Schema.NativeNames.DefaultSchema)).Sql, cancellationToken).ConfigureAwait(false);

    /// <summary>Attaches the ReactiveDB databases of tables, whose rows then need no copy.</summary>
    /// <param name="tables">New selection.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion after every database is attached.</returns>
    private async Task AttachAsync(HubTable[] tables, CancellationToken cancellationToken)
    {
        foreach (var table in tables)
        {
            if (table.Attachment is not null || table.Source is not NativeSession session)
            {
                continue;
            }

            var store = session.Attachments.Store(table.Origin.Item.Database);
            table.Attachment = AliasOf(store)
                ?? (await Engine.Attachments.AttachAsync(Engine.Attachments.Suggest(session.Name), store, true, cancellationToken).ConfigureAwait(false)).Alias;
        }
    }

    /// <summary>Detaches databases that no selected table needs.</summary>
    /// <param name="tables">New selection.</param>
    /// <returns>Completion after they are detached.</returns>
    private async Task DetachAsync(HubTable[] tables)
    {
        foreach (var alias in (string[])[.. Engine.Attachments.Items.Keys])
        {
            if (!Array.Exists(tables, table => alias.Equals(table.Attachment, StringComparison.OrdinalIgnoreCase)))
            {
                await Engine.Attachments.DetachAsync(alias, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Finds the name of an attached database.</summary>
    /// <param name="store">Database.</param>
    /// <returns>Its name, or null when it is not attached.</returns>
    private string? AliasOf(NativeStore store)
    {
        foreach (var item in Engine.Attachments.Items.Values)
        {
            if (ReferenceEquals(item.Store, store))
            {
                return item.Alias;
            }
        }

        return null;
    }
}
