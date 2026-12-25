// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data;

/// <summary>Data files queried in place. The engine reads text, JSON and Parquet files; the application decodes the other formats.</summary>
internal sealed class FileSession : IDataSession
{
    /// <summary>Discovered files.</summary>
    private readonly FileCatalog _catalog;

    /// <summary>Zero until the entries were listed once.</summary>
    private int _listed;

    /// <summary>Initializes a new instance of the <see cref="FileSession"/> class.</summary>
    /// <param name="path">Opened file or directory.</param>
    /// <param name="folder">Directory available to file functions.</param>
    /// <param name="catalog">Discovered files.</param>
    private FileSession(string path, string folder, FileCatalog catalog)
    {
        Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        Location = path;
        Engine = new(NativeStore.CreateMemory(folder), Name, path);
        Folder = folder;
        _catalog = catalog;
        Dialect = SqlDialects.Files(Source);
        Catalog = FileTableCatalog.Create(catalog, () => Engine.Snapshot, folder);
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Adapter => "Files";

    /// <inheritdoc/>
    public ISqlDialect Dialect { get; }

    /// <inheritdoc/>
    public ISchemaCatalog Catalog { get; }

    /// <inheritdoc/>
    public string Location { get; }

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <summary>Gets the in-memory database that runs file functions and joins.</summary>
    internal NativeSession Engine { get; }

    /// <summary>Gets the directory that holds the files, which SQL file functions can read.</summary>
    internal string Folder { get; }

    /// <summary>Gets a signal with the name of an entry that is read in another way now, or an empty string after the files were read again. A worker thread can raise it.</summary>
    internal Signal<string> Changed { get; } = new();

    /// <summary>Gets a remark about files that are not listed, or null when all are.</summary>
    internal string? Notice => _catalog.Notice;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IQueryChannel OpenChannel() => new FileChannel(Engine.OpenChannel(), _catalog);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IRelationReader OpenReader() => new CountedReader(new FileRelationReader(ExecuteAsync, Dialect), Find);

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Listing the source again finds new files. The first list follows directly after the discovery.
        if (parent is null && Interlocked.Exchange(ref _listed, 1) != 0)
        {
            _ = await RefreshAsync(cancellationToken).ConfigureAwait(false);
        }

        await foreach (var item in Catalog.BrowseAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<TableModel> DescribeAsync(CatalogItem relation, CancellationToken cancellationToken) => Catalog.DescribeAsync(relation, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => ScriptResult.RunAsync(OpenChannel(), sql, cancellationToken);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string SelectSql(CatalogItem relation) => $"SELECT * FROM {Source(relation)};";

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Files are read only. Export the results, or import them into a database.");

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        Changed.Dispose();
        return Engine.DisposeAsync();
    }

    /// <summary>Opens a file, a lakehouse table, or a directory of data files.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The session.</returns>
    internal static async Task<FileSession> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var place = LinkedPath.Resolve(path);
        var catalog = await FileCatalog.DiscoverAsync(place, cancellationToken).ConfigureAwait(false);
        return new(path, Directory.Exists(place) ? place : Path.GetDirectoryName(place)!, catalog);
    }

    /// <summary>Gets the SQL that reads a relation, which is written after FROM.</summary>
    /// <param name="relation">Relation in the explorer.</param>
    /// <returns>A file function or a name.</returns>
    internal string Source(CatalogItem relation) => _catalog.Find(relation.Name)?.Source ?? relation.Name;

    /// <summary>Gets the files behind an entry.</summary>
    /// <param name="relation">Relation in the explorer.</param>
    /// <returns>The relation, or null when it no longer exists.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FileRelation? Find(CatalogItem relation) => _catalog.Find(relation.Name);

    /// <summary>Gets the first entry of a file.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The relation, or null when the source does not have the file.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FileRelation? FindPath(string path) => _catalog.FindPath(path);

    /// <summary>Adds an entry, such as an older version of a table. It stays until the source closes.</summary>
    /// <param name="relation">Entry.</param>
    /// <returns>The entry for the explorer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal CatalogItem Add(FileRelation relation) => _catalog.Add(relation with { Origin = relation.Origin with { IsAdded = true } }).Item;

    /// <summary>Removes an entry that was added. The files stay.</summary>
    /// <param name="relation">Relation in the explorer.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Remove(CatalogItem relation) => _catalog.Remove(relation.Name);

    /// <summary>Reads the columns of a file again, because its limits have changed.</summary>
    /// <param name="path">Full path.</param>
    internal void Renew(string path)
    {
        _catalog.Renew(path);
        Changed.OnNext(string.Empty);
    }

    /// <summary>Looks for new, changed and removed files.</summary>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>What has changed.</returns>
    internal async Task<FileChanges> RefreshAsync(CancellationToken cancellationToken)
    {
        var changes = await _catalog.RefreshAsync(cancellationToken).ConfigureAwait(false);
        if (!changes.IsEmpty && !Changed.IsDisposed)
        {
            Changed.OnNext(string.Empty);
        }

        return changes;
    }

    /// <summary>Gets how a text file is read.</summary>
    /// <param name="relation">Relation in the explorer.</param>
    /// <returns>The options, or null for other formats.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal TextOptions? TextOptions(CatalogItem relation) => _catalog.Find(relation.Name)?.Text?.Options;

    /// <summary>Changes how a text file is read. Queries and columns requested afterwards use the new options.</summary>
    /// <param name="relation">Relation in the explorer.</param>
    /// <param name="options">New options.</param>
    internal void SetTextOptions(CatalogItem relation, TextOptions options)
    {
        _catalog.SetText(relation.Name, options);
        Changed.OnNext(relation.Name);
    }

    /// <summary>Changes how the objects of a JSON file become rows.</summary>
    /// <param name="relation">Relation in the explorer.</param>
    /// <param name="layout">New way.</param>
    internal void SetJson(CatalogItem relation, JsonLayout layout)
    {
        _catalog.SetJson(relation.Name, layout);
        Changed.OnNext(relation.Name);
    }
}
