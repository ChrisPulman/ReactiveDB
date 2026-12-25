// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Counts the rows of tables whose source does not store their number, such as SQLite.</summary>
internal static class RowCounts
{
    /// <summary>Adds the missing numbers of rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="tables">Tables and views.</param>
    /// <param name="progress">Receives the table that is counted.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The same tables with their numbers. Views stay without one, because counting them runs their query.</returns>
    internal static async Task<IReadOnlyList<TableModel>> AddAsync(IDataSession session, IReadOnlyList<TableModel> tables, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var counted = new TableModel[tables.Count];
        IRelationReader? reader = null;
        try
        {
            for (var index = 0; index < counted.Length; index++)
            {
                var table = tables[index];
                counted[index] = table;
                if (table is not { Rows: null, Item.Kind: CatalogKind.Table })
                {
                    continue;
                }

                progress.Report(new($"Counting the rows of {table.Item.Name}", (double)index / counted.Length));
                reader ??= session.OpenReader();
                counted[index] = table with { Rows = await reader.CountAsync(new(table, [], []), cancellationToken).ConfigureAwait(false), IsExactCount = true };
            }
        }
        finally
        {
            if (reader is not null)
            {
                await reader.DisposeAsync().ConfigureAwait(false);
            }
        }

        return counted;
    }
}
