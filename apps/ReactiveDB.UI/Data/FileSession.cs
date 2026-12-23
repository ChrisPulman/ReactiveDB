// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Data files queried in place. The engine reads text and Parquet files; row adapters read the other formats.</summary>
internal sealed class FileSession : IDataSession
{
    /// <summary>In-memory database that runs file functions and joins.</summary>
    private readonly NativeSession _engine;

    /// <summary>Discovered files.</summary>
    private readonly FileCatalog _catalog;

    /// <summary>Initializes a new instance of the <see cref="FileSession"/> class.</summary>
    /// <param name="path">Opened file or directory.</param>
    /// <param name="root">Directory available to file functions.</param>
    /// <param name="catalog">Discovered files.</param>
    private FileSession(string path, string? root, FileCatalog catalog)
    {
        Name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        Location = path;
        _engine = new(NativeStore.CreateMemory(root), Name, path);
        _catalog = catalog;
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Adapter => "Files";

    /// <inheritdoc/>
    public string Location { get; }

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => string.Empty;

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (parent is null)
        {
            foreach (var file in _catalog.EngineFiles)
            {
                yield return new(CatalogKind.Table, Path.GetFileName(file), null, FileFormats.SqlFormat(file));
            }

            foreach (var relation in _catalog.Relations.Values)
            {
                yield return relation.Item;
            }

            yield break;
        }

        if (_catalog.Relations.TryGetValue(parent.Name, out var source))
        {
            foreach (var column in await source.ColumnsAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return column;
            }

            yield break;
        }

        var described = await _engine.ExecuteAsync($"DESCRIBE SELECT * FROM {FileFormats.SqlSource(parent.Name)}", cancellationToken).ConfigureAwait(false);
        await foreach (var row in described.Rows!.Rows.ConfigureAwait(false))
        {
            yield return new(CatalogKind.Column, CellText.Format(row[0]), null, CellText.Format(row[1]));
        }
    }

    /// <inheritdoc/>
    public async ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        var statements = SqlScript.Split(sql);
        return statements.Count == 1 && SqlScript.SourceName(statements[0]) is { } name && _catalog.Relations.TryGetValue(name, out var relation)
            ? new(await relation.QueryAsync(statements[0], cancellationToken).ConfigureAwait(false), 0, 1)
            : await _engine.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public string SelectSql(CatalogItem relation, int limit) => $"SELECT * FROM {FileFormats.SqlSource(relation.Name) ?? relation.Name} LIMIT {limit};";

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Files are read only. Export the results, or import them into a database.");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => _engine.DisposeAsync();

    /// <summary>Opens a file, a lakehouse table, or a directory of data files.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>The session.</returns>
    internal static async Task<FileSession> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var catalog = await FileCatalog.DiscoverAsync(path, cancellationToken).ConfigureAwait(false);
        return new(path, Directory.Exists(path) ? path : NativeStore.Root(path), catalog);
    }
}
