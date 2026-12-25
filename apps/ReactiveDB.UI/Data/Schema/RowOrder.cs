// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Completes the order of a query, because equal rows could otherwise move between two pages.</summary>
internal static class RowOrder
{
    /// <summary>Adds the key columns that the order does not contain.</summary>
    /// <param name="query">Rows to read.</param>
    /// <returns>The same rows in an order that places every row, or the same query when the table has no key.</returns>
    internal static TableQuery Complete(TableQuery query)
    {
        var sort = new List<SortColumn>(query.Sort);
        foreach (var name in query.Table.RowKey)
        {
            if (!Contains(query.Sort, name))
            {
                sort.Add(new(name, false));
            }
        }

        return sort.Count == query.Sort.Count ? query : query with { Sort = sort };
    }

    /// <summary>Reports whether a column belongs to the primary key, which never stores a missing value.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Whether the column is part of the primary key.</returns>
    internal static bool IsPrimary(TableModel table, string name)
    {
        if (table.Keys is not [{ IsPrimary: true } key, ..])
        {
            return false;
        }

        foreach (var column in key.Columns)
        {
            if (column == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether an order contains a column.</summary>
    /// <param name="sort">Order.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Whether the column is part of the order.</returns>
    internal static bool Contains(IReadOnlyList<SortColumn> sort, string name)
    {
        foreach (var column in sort)
        {
            if (column.Column == name)
            {
                return true;
            }
        }

        return false;
    }
}
