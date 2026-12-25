// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Describes data files as tables. Only names and types are read, never the rows.</summary>
/// <param name="files">Discovered files.</param>
/// <param name="snapshot">Gets the database state that runs file functions.</param>
/// <param name="folder">Directory that holds the files.</param>
internal sealed class FileTableCatalog(FileCatalog files, Func<DatabaseSnapshot> snapshot, string folder) : ICatalogSource
{
    /// <summary>Why rows cannot be edited.</summary>
    private const string ReadOnlyReason = "Files are read only. Import the file into a database to change its rows.";

    /// <summary>Extension of files that store their row count.</summary>
    private const string ParquetExtension = ".parquet";

    /// <summary>SQL type of values without a more precise one.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>SQL types by the .NET type of a sampled value.</summary>
    private static readonly FrozenDictionary<string, string> Types = new Dictionary<string, string>
    {
        [nameof(Boolean)] = "BOOLEAN",
        [nameof(SByte)] = "TINYINT",
        [nameof(Byte)] = "UTINYINT",
        [nameof(Int16)] = "SMALLINT",
        [nameof(UInt16)] = "USMALLINT",
        [nameof(Int32)] = "INTEGER",
        [nameof(UInt32)] = "UINTEGER",
        [nameof(Int64)] = "BIGINT",
        [nameof(UInt64)] = "UBIGINT",
        [nameof(Half)] = "REAL",
        [nameof(Single)] = "REAL",
        [nameof(Double)] = "DOUBLE",
        [nameof(Decimal)] = "DECIMAL",
        [typeof(byte[]).Name] = "BLOB",
        [nameof(Guid)] = "UUID",
        [nameof(DateOnly)] = "DATE",
        [nameof(TimeOnly)] = "TIME",
        [nameof(DateTime)] = "TIMESTAMP",
        [nameof(DateTimeOffset)] = "TIMESTAMPTZ",
    }.ToFrozenDictionary();

    /// <summary>Columns that were already read, so that a search can include them.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<ColumnModel>> _known = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public bool HasSchemas => false;

    /// <inheritdoc/>
    public bool KeepsOrder => true;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> ScopesAsync(CatalogItem? parent, CancellationToken cancellationToken) => AsyncEnumerable.Empty<CatalogItem>();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogScope scope, CancellationToken cancellationToken) => Items().ToAsyncEnumerable();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<CatalogCounts> CountAsync(CatalogScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(default(CatalogCounts));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> ProgramsAsync(CatalogScope scope, CatalogKind kind, CancellationToken cancellationToken) => AsyncEnumerable.Empty<CatalogItem>();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<ReferenceGraph> ReferencesAsync(string? database, CancellationToken cancellationToken) => ValueTask.FromResult(new ReferenceGraph(true));

    /// <inheritdoc/>
    public async ValueTask ReadAsync(CatalogScope scope, ModelParts parts, ModelBuilder builder, CancellationToken cancellationToken)
    {
        foreach (var item in Items())
        {
            if (scope.Name is not null && !item.Name.Equals(scope.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var draft = builder.Find(null, item.Name) ?? builder.Add(item);
            draft.ReadOnlyReason = ReadOnlyReason;
            try
            {
                draft.Columns.AddRange(await ColumnsAsync(item, cancellationToken).ConfigureAwait(false));
                await MeasureAsync(draft, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (scope.Name is null && error is not OperationCanceledException)
            {
                // One damaged file must not hide the others.
                draft.ReadOnlyReason = ErrorText.For(error);
            }

            builder.Count();
        }
    }

    /// <inheritdoc/>
    public ValueTask<List<CatalogItem>> SearchAsync(CatalogSearch search, int limit, CancellationToken cancellationToken)
    {
        var relations = new List<CatalogItem>();
        var columns = new List<CatalogItem>();
        foreach (var item in Items())
        {
            if (search.Matches(string.Empty, item.Name))
            {
                relations.Add(item);
            }

            foreach (var column in _known.GetValueOrDefault(item.Name) ?? [])
            {
                if (search.Matches(item.Name, column.Name))
                {
                    columns.Add(new(CatalogKind.Column, column.Name, null, column.Type) { Owner = item.Name });
                }
            }
        }

        return ValueTask.FromResult(search.Select(relations, columns, limit));
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<List<DependentModel>?> DependentsAsync(CatalogScope scope, CancellationToken cancellationToken) => ValueTask.FromResult<List<DependentModel>?>([]);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<SequenceDetails?> SequenceAsync(CatalogItem item, CancellationToken cancellationToken) => ValueTask.FromResult<SequenceDetails?>(null);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<RoutineDetails?> RoutineAsync(CatalogItem item, CancellationToken cancellationToken) => ValueTask.FromResult<RoutineDetails?>(null);

    /// <summary>Creates the catalog of a file session.</summary>
    /// <param name="files">Discovered files.</param>
    /// <param name="snapshot">Gets the database state that runs file functions.</param>
    /// <param name="folder">Directory that holds the files.</param>
    /// <returns>The catalog.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SchemaCatalog Create(FileCatalog files, Func<DatabaseSnapshot> snapshot, string folder) => new(new FileTableCatalog(files, snapshot, folder));

    /// <summary>Names the SQL type of values that the application decodes.</summary>
    /// <param name="type">Name of their .NET type.</param>
    /// <returns>The SQL type. Structures and unknown values are shown as text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string SqlType(string type) => Types.GetValueOrDefault(type, TextType);

    /// <summary>Lists the files, worksheets and named ranges in display order.</summary>
    /// <returns>Table entries.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private CatalogItem[] Items() => Array.ConvertAll(files.Relations, static relation => relation.Item);

    /// <summary>Reads the names and types of one file and remembers them for searches.</summary>
    /// <param name="item">File entry.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Columns in order.</returns>
    private async ValueTask<IReadOnlyList<ColumnModel>> ColumnsAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        var columns = new List<ColumnModel>();
        if (files.Find(item.Name) is { } relation)
        {
            foreach (var column in await relation.ColumnsAsync(snapshot(), folder, cancellationToken).ConfigureAwait(false))
            {
                // Files that the application decodes report .NET types, and the engine reports its own.
                var type = column.Detail ?? TextType;
                columns.Add(new(column.Name, relation.Open is null ? type : SqlType(type), Original: column.Name));
            }
        }

        _known[item.Name] = columns;
        return columns;
    }

    /// <summary>Adds the size of a file, and its row count when the format stores one.</summary>
    /// <param name="draft">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask MeasureAsync(TableDraft draft, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, draft.Item.Name);
        if (!File.Exists(path))
        {
            return;
        }

        draft.Bytes = new FileInfo(path).Length;
        if (!Path.GetExtension(path).Equals(ParquetExtension, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var stream = TableFiles.OpenShared(path);
        await using var owned = stream.ConfigureAwait(false);
        draft.Rows = (await Parquet.ReadFileMetadataAsync(stream, cancellationToken).ConfigureAwait(false)).RowCount;
        draft.IsExactCount = true;
    }
}
