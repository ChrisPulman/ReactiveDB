// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Copies the rows of a table into a new table with the same or fewer columns.</summary>
internal static class RowCopy
{
    /// <summary>Writes the step that copies the rows. Numbered columns get new numbers, and computed columns get new values.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="source">Table with the rows.</param>
    /// <param name="table">New table. Its columns know the column that they came from.</param>
    /// <returns>The step, or null when the tables have no column in common.</returns>
    internal static DesignStep? Write(ISqlDialect dialect, TableModel source, TableModel table)
    {
        var from = new List<string>();
        var to = new List<string>();
        foreach (var column in table.Columns)
        {
            if (column is not { Original: { } original, IsWritten: false } || DesignEdits.IsNumbered(column) || source.Column(original) is null)
            {
                continue;
            }

            from.Add(dialect.Column(original));
            to.Add(dialect.Declared(column.Name));
        }

        const string separator = ", ";
        return from.Count == 0
            ? null
            : new(
                $"INSERT INTO {dialect.Relation(table.Item)} ({string.Join(separator, to)})\nSELECT {string.Join(separator, from)} FROM {dialect.Relation(source.Item)}",
                $"Copy the rows of {source.Item.Name}");
    }
}
