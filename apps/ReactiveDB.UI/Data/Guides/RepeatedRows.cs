// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Finds totals that count the same row several times, because a connected table has more than one row for it.</summary>
internal static class RepeatedRows
{
    /// <summary>Explains the first total that can be too large.</summary>
    /// <param name="question">Question.</param>
    /// <param name="tables">Definitions by the names within the question.</param>
    /// <returns>The explanation with what to do, or null when every total is right.</returns>
    internal static string? Describe(Question question, IReadOnlyDictionary<string, TableModel> tables)
    {
        foreach (var field in question.Fields)
        {
            // The smallest, largest and different values stay the same when rows repeat.
            if (field.Total is not (TotalKind.Sum or TotalKind.Average) || field.Uses() is not { Count: not 0 } columns)
            {
                continue;
            }

            if (FindSeveral(question, tables, columns) is not { } several)
            {
                continue;
            }

            var name = question.Table(columns[0].Table)?.Name;
            return $"The {QuestionText.Value(field)} can be wrong. A row of {name} counts once for every row of {several} that belongs to it. "
                + $"Remove {several}, or calculate with a column of {several}.";
        }

        return null;
    }

    /// <summary>Finds a table that can have several rows for one row of the tables of a total.</summary>
    /// <param name="question">Question.</param>
    /// <param name="tables">Definitions by the names within the question.</param>
    /// <param name="columns">Columns of the total.</param>
    /// <returns>The table name, or null.</returns>
    private static string? FindSeveral(Question question, IReadOnlyDictionary<string, TableModel> tables, IReadOnlyList<QuestionColumn> columns)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            _ = reached.Add(column.Table);
        }

        // First every table with at most one row for the ones before, so that a total over several tables is not mistaken.
        while (Next(question, tables, reached, true) is { } single)
        {
            _ = reached.Add(single.Alias);
        }

        return Next(question, tables, reached, false)?.Name;
    }

    /// <summary>Finds a table that is connected with the reached ones.</summary>
    /// <param name="question">Question.</param>
    /// <param name="tables">Definitions by the names within the question.</param>
    /// <param name="reached">Names of the reached tables.</param>
    /// <param name="isSingle">Whether the table has at most one row for them, or more.</param>
    /// <returns>The table, or null.</returns>
    private static QuestionTable? Next(Question question, IReadOnlyDictionary<string, TableModel> tables, HashSet<string> reached, bool isSingle)
    {
        foreach (var table in question.Tables)
        {
            if (!reached.Contains(table.Alias) && Links(question, table, reached) is { Count: not 0 } links && tables.TryGetValue(table.Alias, out var model) && IsSingle(model, links) == isSingle)
            {
                return table;
            }
        }

        return null;
    }

    /// <summary>Lists the columns that connect a table with the reached ones.</summary>
    /// <param name="question">Question.</param>
    /// <param name="table">Table.</param>
    /// <param name="reached">Names of the reached tables.</param>
    /// <returns>Columns of the table.</returns>
    private static List<string> Links(Question question, QuestionTable table, HashSet<string> reached)
    {
        var columns = new List<string>();
        foreach (var link in table.Links)
        {
            if (reached.Contains(link.Left.Table))
            {
                columns.Add(link.Column);
            }
        }

        foreach (var other in question.Tables)
        {
            foreach (var link in other.Links)
            {
                if (link.Left.Table == table.Alias && reached.Contains(other.Alias))
                {
                    columns.Add(link.Left.Name);
                }
            }
        }

        return columns;
    }

    /// <summary>Reports whether values of columns find at most one row.</summary>
    /// <param name="table">Table.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>Whether they contain a unique key. A table without any, such as a file or a view, counts as single unless the columns refer to another table, as those of detail rows do.</returns>
    private static bool IsSingle(TableModel table, List<string> columns)
    {
        foreach (var key in table.Keys)
        {
            if (Contains(columns, key.Columns))
            {
                return true;
            }
        }

        foreach (var index in table.Indexes)
        {
            if (index is { IsUnique: true, Filter: null } && Contains(columns, index.Parts))
            {
                return true;
            }
        }

        foreach (var relation in table.ForeignKeys)
        {
            if (Contains(columns, relation.Columns))
            {
                return false;
            }
        }

        return table.Keys.Count == 0;
    }

    /// <summary>Reports whether a list has every name of another one.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="key">Columns of a key.</param>
    /// <returns>Whether nothing is missing.</returns>
    private static bool Contains(List<string> columns, IReadOnlyList<string> key)
    {
        foreach (var name in key)
        {
            if (!columns.Contains(name))
            {
                return false;
            }
        }

        return key.Count != 0;
    }
}
