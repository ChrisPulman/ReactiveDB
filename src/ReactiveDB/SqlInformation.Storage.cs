// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Exposes logical storage metadata and physical allocation observations.</summary>
internal sealed partial class SqlInformation : ISqlCatalogKeys
{
    /// <summary>Stable field order shared by formatted and numeric size reports.</summary>
    private static readonly SqlMetadata Sizes = new("database_name database_size block_size total_blocks used_blocks free_blocks wal_size memory_usage memory_limit");

    /// <summary>Physical format and logical catalog counts.</summary>
    private static readonly SqlMetadata StorageFields = new("database_name format checkpoint_bytes block_size total_blocks wal_bytes memory_bytes table_count row_count");

    /// <summary>Gets the checkpoint location privately held by a file-backed snapshot.</summary>
    internal string? StoragePath { get; init; }

    /// <summary>Gets the optional statement-local attachment route.</summary>
    internal SqlAttachmentRoute? StorageRoute { get; init; }

    /// <summary>Gets the session search path at the time of binding.</summary>
    internal string[] StorageSearchPath { get; init; } = SqlSession.PathOf(null);

    /// <summary>Gets the pinned catalog for memory estimation.</summary>
    private System.Collections.Immutable.ImmutableDictionary<string, ITableState> StorageTables => tables;

    /// <summary>Observes physical sizes without loading payloads or scheduling a checkpoint.</summary>
    /// <param name="catalogs">Captured alias and source pairs.</param>
    /// <param name="report">Report identifier.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>One measurement per alias.</returns>
    internal static async IAsyncEnumerable<object?[]> StorageRows(
        List<(string Name, SqlInformation Source)> catalogs,
        string report,
        [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var (name, source) in catalogs)
        {
            token.ThrowIfCancellationRequested();
            var memory = SqlStorageMemory.Estimate(source.StorageTables, token);
            var (bytes, size, blocks, wal, format) = source.StoragePath is { } path
                ? await SqlStorageFiles.MeasureAsync(path, token).ConfigureAwait(false)
                : (0L, 0L, 0L, 0L, "Memory");
            if (report == "PRAGMA_METADATA_INFO")
            {
                var (relations, rows) = source.StorageCounts(token);
                yield return [name, format, bytes, size, blocks, wal, memory, relations, rows];
            }
            else if (report == "PRAGMA_DATABASE_SIZE")
            {
                yield return [name, SqlStorageBytes.Format(bytes), size, blocks, blocks, 0L, SqlStorageBytes.Format(wal), SqlStorageBytes.Format(memory), null];
            }
            else
            {
                yield return [name, bytes, size, blocks, blocks, 0L, wal, memory, null];
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    bool ISqlCatalogKeys.Contains(string key) => tables.ContainsKey(key);

    /// <summary>Resolves a decoded table argument through the selected schema or explicit catalog.</summary>
    /// <param name="parts">One to three decoded name components.</param>
    /// <returns>Captured table definition.</returns>
    /// <exception cref="KeyNotFoundException">An explicitly named catalog is missing.</exception>
    internal ITableState StorageTable(List<string> parts)
    {
        var scope = new SqlNameScope(definitions, StorageRoute?.Path ?? StorageSearchPath, this, definitions.HasTemporary);
        if (parts.Count == 1)
        {
            return Stored(scope.Find(parts[0]) ?? parts[0]);
        }

        if (StorageRoute?.ExplicitSnapshot(parts[0]) is { } snapshot)
        {
            return snapshot.ResolveTable(parts.Count == 2 ? parts[1] : SqlSchemaNames.Key(parts[1], parts[2]));
        }

        if (parts.Count == 3 && !parts[0].Equals(Catalog, StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"Unknown catalog '{parts[0]}'.");
        }

        const int schemaPosition = 2;
        return Stored(scope.Key(scope.Schema(parts[^schemaPosition]), parts[^1]));
    }

    /// <summary>Gets a relation by its catalog key.</summary>
    /// <param name="key">Catalog key.</param>
    /// <returns>The relation.</returns>
    /// <exception cref="KeyNotFoundException">The catalog has no such relation.</exception>
    private ITableState Stored(string key) => tables.GetValueOrDefault(key) ?? throw SqlMissingTable.Create(key);

    /// <summary>Captures each catalog at bind time before any asynchronous file access.</summary>
    /// <param name="name">Report identifier.</param>
    /// <param name="statement">Requested operators.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>A projection over the captured catalog set.</returns>
    private SqlResult StorageReport(string name, Match statement, CancellationToken token)
    {
        var catalogs = StorageRoute?.StorageCatalogs(token) ?? [(Catalog, this)];
        var fields = name == "PRAGMA_METADATA_INFO" ? StorageFields : Sizes;
        return fields.BindAsyncRows(StorageRows(catalogs, name, token), statement, token);
    }

    /// <summary>Counts visible base relations and rows without reading any values.</summary>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Table and row totals.</returns>
    private (long Relations, long Rows) StorageCounts(CancellationToken token)
    {
        var relations = 0L;
        var rows = 0L;
        foreach (var entry in tables.Values)
        {
            token.ThrowIfCancellationRequested();
            if (entry.RowCount is not { } count)
            {
                continue;
            }

            relations++;
            rows = checked(rows + count);
        }

        return (relations, rows);
    }
}
