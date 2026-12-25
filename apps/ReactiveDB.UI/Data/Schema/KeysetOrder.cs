// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Continues an ordered query after or before a known row by comparing its sort columns.</summary>
internal sealed class KeysetOrder
{
    /// <summary>Ordered query whose sort columns place every row.</summary>
    private readonly TableQuery _query;

    /// <summary>Sort columns with their positions in a row.</summary>
    private readonly (ColumnModel Column, int Ordinal, bool Descending)[] _columns;

    /// <summary>Initializes a new instance of the <see cref="KeysetOrder"/> class.</summary>
    /// <param name="query">Ordered query.</param>
    /// <param name="columns">Sort columns with their positions.</param>
    private KeysetOrder(TableQuery query, (ColumnModel Column, int Ordinal, bool Descending)[] columns)
    {
        _query = query;
        _columns = columns;
    }

    /// <summary>Creates the order when comparing keys is exact.</summary>
    /// <param name="query">Query with a complete order.</param>
    /// <returns>The order, or null when a sort column can be missing or no key places every row.</returns>
    internal static KeysetOrder? Create(TableQuery query)
    {
        var table = query.Table;
        if (table.RowKey.Count == 0)
        {
            return null;
        }

        var columns = new (ColumnModel, int, bool)[query.Sort.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            var sort = query.Sort[index];
            var ordinal = Ordinal(table.Columns, sort.Column);
            if (ordinal < 0 || !(table.Columns[ordinal].Required || RowOrder.IsPrimary(table, sort.Column)))
            {
                return null;
            }

            columns[index] = (table.Columns[ordinal], ordinal, sort.Descending);
        }

        return new(query, columns);
    }

    /// <summary>Reports whether every sort value of a row compares in SQL exactly as it was read.</summary>
    /// <param name="row">Border row.</param>
    /// <returns>Whether paging can continue from the row.</returns>
    internal bool Accepts(object?[] row)
    {
        foreach (var (_, ordinal, _) in _columns)
        {
            if (row[ordinal] is not { } value || !(value is string or Guid or decimal || Convert.GetTypeCode(value) is >= TypeCode.SByte and <= TypeCode.UInt64))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Creates the queries that return the rows beyond a border, nearest first.</summary>
    /// <param name="row">Border row.</param>
    /// <param name="backward">Whether to read towards the start.</param>
    /// <returns>Queries whose results follow each other. Each one shares fewer leading values with the border.</returns>
    internal IEnumerable<TableQuery> Beyond(object?[] row, bool backward)
    {
        var sort = new SortColumn[_columns.Length];
        for (var index = 0; index < sort.Length; index++)
        {
            sort[index] = new(_columns[index].Column.Name, _columns[index].Descending ^ backward);
        }

        for (var last = _columns.Length - 1; last >= 0; last--)
        {
            var filters = new List<ColumnFilter>(_query.Filters);
            for (var index = 0; index < last; index++)
            {
                filters.Add(new(_columns[index].Column, FilterOperator.Equal, [row[_columns[index].Ordinal]]));
            }

            filters.Add(new(_columns[last].Column, sort[last].Descending ? FilterOperator.Less : FilterOperator.Greater, [row[_columns[last].Ordinal]]));
            yield return _query with { Filters = filters, Sort = sort };
        }
    }

    /// <summary>Finds a column.</summary>
    /// <param name="columns">Columns in model order.</param>
    /// <param name="name">Exact name.</param>
    /// <returns>The position, or minus one.</returns>
    private static int Ordinal(IReadOnlyList<ColumnModel> columns, string name)
    {
        for (var index = 0; index < columns.Count; index++)
        {
            if (columns[index].Name == name)
            {
                return index;
            }
        }

        return -1;
    }
}
