// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds the keys, conditions, indexes and computed columns of a table that use one of its columns.</summary>
internal static class ColumnUses
{
    /// <summary>Finds every use.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="column">Exact column name.</param>
    /// <returns>Dependent entries of the same table.</returns>
    internal static List<DependentModel> Find(TableModel table, string column)
    {
        var uses = new List<DependentModel>();
        foreach (var key in table.Keys)
        {
            Add(uses, NameList.Contains(key.Columns, column), CatalogEntries.Key(table, key), DependencyKind.Key);
        }

        foreach (var key in table.ForeignKeys)
        {
            Add(uses, NameList.Contains(key.Columns, column), CatalogEntries.ForeignKey(table, key), DependencyKind.ForeignKey);
        }

        foreach (var check in table.Checks)
        {
            Add(uses, SqlExpression.Mentions(check.Expression, column), CatalogEntries.Check(table, check), DependencyKind.Check);
        }

        foreach (var index in table.Indexes)
        {
            Add(uses, IsIndexed(index, column), CatalogEntries.Index(table, index), DependencyKind.Index);
        }

        foreach (var other in table.Columns)
        {
            Add(uses, other.Name != column && SqlExpression.Mentions(other.Computed, column), CatalogEntries.Column(table, other), DependencyKind.Computed);
        }

        return uses;
    }

    /// <summary>Reports whether an index needs a column.</summary>
    /// <param name="index">Index.</param>
    /// <param name="column">Exact column name.</param>
    /// <returns>Whether a part, the condition or the statement uses it.</returns>
    private static bool IsIndexed(IndexModel index, string column)
    {
        foreach (var part in index.Parts)
        {
            if (part == column || SqlExpression.Mentions(part, column))
            {
                return true;
            }
        }

        return SqlExpression.Mentions(index.Filter, column);
    }

    /// <summary>Adds a use.</summary>
    /// <param name="uses">Destination.</param>
    /// <param name="isUsed">Whether the entry uses the column.</param>
    /// <param name="item">Entry.</param>
    /// <param name="kind">Kind of use.</param>
    private static void Add(List<DependentModel> uses, bool isUsed, CatalogItem item, DependencyKind kind)
    {
        if (isUsed)
        {
            uses.Add(new(item, kind, item.Detail));
        }
    }
}
