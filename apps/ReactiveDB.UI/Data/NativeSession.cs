// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data;

/// <summary>A ReactiveDB database file or in-memory database.</summary>
internal sealed class NativeSession : IDataSession
{
    /// <summary>Types declared for imported columns.</summary>
    internal static readonly SqlTypeNames TypeNames = new(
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

    /// <summary>Schema omitted from generated names.</summary>
    private const string MainSchema = NativeScope.MainSchema;

    /// <summary>Name of the primary catalog.</summary>
    private const string PrimaryCatalog = NativeScope.PrimaryCatalog;

    /// <summary>Publishes commits.</summary>
    private readonly NativeChanges _changes;

    /// <summary>Initializes a new instance of the <see cref="NativeSession"/> class.</summary>
    /// <param name="store">Open database owned by the session.</param>
    /// <param name="name">Display name.</param>
    /// <param name="location">Path or description.</param>
    internal NativeSession(NativeStore store, string name, string location)
    {
        Store = store;
        Name = name;
        Location = location;
        Attachments = new(store);
        _changes = new(store, Attachments);
        Catalog = NativeCatalog.Create(Databases);
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Adapter => "ReactiveDB";

    /// <inheritdoc/>
    public ISqlDialect Dialect => SqlDialects.Native;

    /// <inheritdoc/>
    public ISchemaCatalog Catalog { get; }

    /// <inheritdoc/>
    public IRowEditor? Editor => IsReadOnly ? null : new AttachedRowEditor(Attachments, Dialect);

    /// <inheritdoc/>
    public string Location { get; }

    /// <inheritdoc/>
    public bool IsReadOnly => Store.IsReadOnly;

    /// <inheritdoc/>
    public bool CanImport => !IsReadOnly;

    /// <inheritdoc/>
    public IObservable<long> Changes => _changes.Versions;

    /// <inheritdoc/>
    public string StarterSql => "SHOW ALL TABLES;";

    /// <summary>Gets the open database: its file, schema, writer lock and pinned states.</summary>
    internal NativeStore Store { get; }

    /// <summary>Gets the open file, or null for an in-memory database.</summary>
    internal DatabaseFile? File => Store.File;

    /// <summary>Gets a value indicating whether this is a private copy of a database that another program uses.</summary>
    internal bool IsCopy => Store.Path is { } path && path != Location;

    /// <summary>Gets the databases attached to this session.</summary>
    internal NativeAttachments Attachments { get; }

    /// <summary>Gets the current state of the database. Metadata is always read from a state and never from an editor.</summary>
    internal DatabaseSnapshot Snapshot => Store.Current;

    /// <summary>Gets the changes made by this application that can be undone.</summary>
    internal UndoLog Undo => Store.Undo;

    /// <summary>Gets the states kept for undo, comparison and versions.</summary>
    internal SnapshotPins Pins => Store.Pins;

    /// <summary>Gets or sets the only directory that queries can read and write, or null for none.</summary>
    internal string? WorkingFolder
    {
        get => Store.WorkingFolder;
        set => Store.WorkingFolder = value;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IQueryChannel OpenChannel() => new NativeChannel(Store, Attachments);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new NativeRelationReader(name => Attachments.Store(name).Current, Dialect);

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
    public string SelectSql(CatalogItem relation) => $"SELECT * FROM {QualifiedName(relation)};";

    /// <inheritdoc/>
    public async ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        if (!SqlName.IsSimple(table))
        {
            throw new ArgumentException("Use letters, digits and underscores for the table name.", nameof(table));
        }

        var names = SqlName.SimpleAll(rows.Names);
        var columns = new ColumnModel[names.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(names[index], TypeNames.For(rows.Types[index]));
        }

        var request = new StoreRequest(new(CatalogKind.Table, table, MainSchema), StoreMode.Create, columns, []);
        return await StoreAsync(request, rows, progress, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<long> StoreAsync(StoreRequest request, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var stored = await NativeTableWriter.StoreAsync(Attachments.Writable(request.Table.Database), request, rows, progress, cancellationToken).ConfigureAwait(false);
        State.MemoryTrim.Shared.AfterImport(stored, rows.Names.Length);
        return stored;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _changes.DisposeAsync().ConfigureAwait(false);

        await Attachments.DisposeAsync().ConfigureAwait(false);
        await Store.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Opens a database file, or an empty database in memory, for every editor of this session.</summary>
    /// <param name="alias">Name used in SQL. <see cref="NativeAttachments.Suggest"/> proposes one.</param>
    /// <param name="path">Database path, or ":memory:".</param>
    /// <param name="readOnly">Whether changes are refused.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The attachment.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<NativeAttachment> AttachAsync(string alias, string path, bool readOnly, CancellationToken cancellationToken) =>
        Attachments.AttachAsync(alias, path, readOnly, cancellationToken);

    /// <summary>Attaches the database of another open session. Detach it before that session closes.</summary>
    /// <param name="alias">Name used in SQL.</param>
    /// <param name="other">Open session.</param>
    /// <param name="readOnly">Whether changes are refused.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The attachment.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<NativeAttachment> AttachAsync(string alias, NativeSession other, bool readOnly, CancellationToken cancellationToken) =>
        Attachments.AttachAsync(alias, other.Store, readOnly, cancellationToken);

    /// <summary>Detaches a database from every editor. Editors that use it return to the database of the session.</summary>
    /// <param name="alias">Name used in SQL.</param>
    /// <param name="cancellationToken">Stops waiting for a write to that database.</param>
    /// <returns>Completion of the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask DetachAsync(string alias, CancellationToken cancellationToken) => Attachments.DetachAsync(alias, cancellationToken);

    /// <summary>Runs an atomic script without queries after earlier writers finished.</summary>
    /// <param name="sql">Script, which can start with BEGIN and end with COMMIT.</param>
    /// <param name="cancellationToken">Undoes the script.</param>
    /// <returns>The number of changed rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> BatchAsync(string sql, CancellationToken cancellationToken) => Store.BatchAsync(sql, cancellationToken);

    /// <summary>Runs one transaction after earlier writers finished, and again when a writer outside the interface commits first.</summary>
    /// <param name="write">Changes to stage. They must not read a stream that can be read only once.</param>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The committed version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> WriteAsync(Func<DatabaseTransaction, CancellationToken, ValueTask> write, CancellationToken cancellationToken) =>
        Store.WriteAsync(write, cancellationToken);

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

    /// <summary>Gets the newest state of the database of this session, followed by its attachments in order of name.</summary>
    /// <returns>The databases.</returns>
    private CatalogDatabase[] Databases()
    {
        var items = Attachments.Items;
        string[] names = [.. items.Keys];
        Array.Sort(names, StringComparer.OrdinalIgnoreCase);
        var databases = new CatalogDatabase[names.Length + 1];
        databases[0] = CatalogDatabase.From(null, IsReadOnly, Snapshot);
        for (var index = 0; index < names.Length; index++)
        {
            var attachment = items[names[index]];
            databases[index + 1] = CatalogDatabase.From(names[index], attachment.IsReadOnly, attachment.Store.Current);
        }

        return databases;
    }
}
