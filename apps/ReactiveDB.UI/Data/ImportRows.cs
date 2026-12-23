// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Copies a relation between sources.</summary>
internal static class ImportRows
{
    /// <summary>Streams every row of a relation into a new table.</summary>
    /// <param name="source">Source session.</param>
    /// <param name="relation">Source relation.</param>
    /// <param name="target">Destination session.</param>
    /// <param name="table">New table name.</param>
    /// <param name="progress">Stored row count.</param>
    /// <param name="cancellationToken">Stops and removes the import.</param>
    /// <returns>The number of stored rows.</returns>
    /// <exception cref="InvalidDataException">The relation has no columns.</exception>
    internal static async Task<long> RunAsync(
        IDataSession source,
        CatalogItem relation,
        IDataSession target,
        string table,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        var result = await source.ExecuteAsync(source.SelectSql(relation, int.MaxValue), cancellationToken).ConfigureAwait(false);
        var shape = await RowShape.InferAsync(result.Rows!, cancellationToken).ConfigureAwait(false);
        return shape.Names.Length == 0
            ? throw new InvalidDataException($"'{relation.Name}' contains no rows, so its columns are unknown.")
            : await target.ImportAsync(table, shape, progress, cancellationToken).ConfigureAwait(false);
    }
}
