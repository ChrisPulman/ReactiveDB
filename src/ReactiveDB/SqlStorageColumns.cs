// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Describes logical columns without inventing physical row-store segments.</summary>
/// <param name="table">Table from the captured catalog.</param>
/// <param name="detailed">Whether to include row-store detail.</param>
internal sealed class SqlStorageColumns(ITableState table, bool detailed) : ISqlSource
{
    /// <summary>Standard inspection fields.</summary>
    private const string Names = "row_group_id column_name column_id column_path segment_id segment_type start count compression "
        + "stats has_updates persistent block_id block_offset additional_block_ids";

    /// <summary>Standard inspection schema.</summary>
    private static readonly SqlMetadata Fields = new(Names);

    /// <summary>Inspection schema with explanatory detail.</summary>
    private static readonly SqlMetadata DetailedFields = new($"{Names} segment_info");

    /// <inheritdoc/>
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        if (table is SqlView || table.RowCount is null)
        {
            throw new FormatException("Storage inspection requires a base table.");
        }

        return (detailed ? DetailedFields : Fields).Bind(Rows(catalog.Resolve), statement, cancellationToken);
    }

    /// <summary>Reads top-level declarations and their logical row range.</summary>
    /// <param name="resolve">Captured catalog resolver.</param>
    /// <returns>One logical segment per declared column.</returns>
    private IEnumerable<object?[]> Rows(Func<string, ISqlSource> resolve)
    {
        var index = 0;
        foreach (var column in SqlDescribe.Definition(table, resolve))
        {
            object?[] row = [0, column[0], index, $"[{index.ToString(CultureInfo.InvariantCulture)}]", 0, column[1], 0L, table.RowCount, "Uncompressed", null, null, false, null, null, null];
            yield return detailed ? [.. row, "row-store; validity=inline"] : row;
            index++;
        }
    }
}
