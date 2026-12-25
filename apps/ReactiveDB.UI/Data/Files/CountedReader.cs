// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads rows of files, and takes the number of rows from the files themselves where they store it.</summary>
/// <param name="rows">Reads the rows.</param>
/// <param name="find">Finds the file behind a table.</param>
internal sealed class CountedReader(IRelationReader rows, Func<CatalogItem, FileRelation?> find) : IRelationReader
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken) => rows.ReadAsync(query, offset, count, cancellationToken);

    /// <inheritdoc/>
    public async ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken)
    {
        var isComplete = query.Filters.Count == 0 && string.IsNullOrEmpty(query.Find);
        return isComplete && find(query.Table.Item) is { } relation && await FileCount.ReadAsync(relation.Origin, cancellationToken).ConfigureAwait(false) is { } count
            ? count
            : await rows.CountAsync(query, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => rows.DisposeAsync();
}
