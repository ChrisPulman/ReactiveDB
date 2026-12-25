// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Counts the rows that a change concerns.</summary>
internal static class RowTotal
{
    /// <summary>Longest time for a count. The estimate of the source is shown after it.</summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(4);

    /// <summary>Adds the exact number of rows to a definition.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The definition, unchanged when the count takes too long.</returns>
    internal static async Task<TableModel> ReadAsync(IDataSession session, TableModel table, CancellationToken cancellationToken)
    {
        if (table is { IsExactCount: true, Rows: not null } || table.Item.Kind is not CatalogKind.Table)
        {
            return table;
        }

        return await CountAsync(session, new(table, [], []), cancellationToken).ConfigureAwait(false) is { } rows ? table with { Rows = rows, IsExactCount = true } : table;
    }

    /// <summary>Counts the rows without a value.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Number of rows, or null when the count takes too long.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<long?> MissingAsync(IDataSession session, TableModel table, ColumnModel column, CancellationToken cancellationToken) =>
        CountAsync(session, new(table, [new(column, FilterOperator.IsEmpty, [])], []), cancellationToken);

    /// <summary>Counts rows for a limited time.</summary>
    /// <param name="session">Source.</param>
    /// <param name="query">Rows to count.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Number of rows, or null when the count takes too long.</returns>
    private static async Task<long?> CountAsync(IDataSession session, TableQuery query, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_patience);
        try
        {
            return await session.OpenReader().CountAsync(query, limit.Token).ConfigureAwait(false);
        }
        catch (Exception) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
