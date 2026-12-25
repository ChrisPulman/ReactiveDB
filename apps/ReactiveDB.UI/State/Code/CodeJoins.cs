// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Writes the conditions that connect tables by foreign keys.</summary>
/// <param name="naming">Writes names.</param>
internal sealed class CodeJoins(CodeNaming naming)
{
    /// <summary>Writes the conditions between two tables.</summary>
    /// <param name="leftName">First table as the statement writes it.</param>
    /// <param name="left">First table.</param>
    /// <param name="rightName">Second table as the statement writes it.</param>
    /// <param name="right">Second table.</param>
    /// <returns>Conditions as SQL.</returns>
    internal List<string> Conditions(string leftName, TableModel left, string rightName, TableModel right)
    {
        var conditions = new List<string>();
        Add(conditions, (rightName, right), (leftName, left));
        if (!ReferenceEquals(left, right))
        {
            Add(conditions, (leftName, left), (rightName, right));
        }

        return conditions;
    }

    /// <summary>Reports whether a foreign key leads to a table.</summary>
    /// <param name="key">Foreign key.</param>
    /// <param name="table">Table.</param>
    /// <returns>Whether the names are equal.</returns>
    private static bool LeadsTo(ForeignKeyModel key, TableModel table) =>
        key.Target.Name == table.Item.Name && (key.Target.Schema is null || table.Item.Schema is null || key.Target.Schema == table.Item.Schema);

    /// <summary>Adds the conditions of the foreign keys from one table to another.</summary>
    /// <param name="conditions">Destination.</param>
    /// <param name="from">Table with the keys.</param>
    /// <param name="to">Referenced table.</param>
    private void Add(List<string> conditions, (string Name, TableModel Table) from, (string Name, TableModel Table) to)
    {
        foreach (var key in from.Table.ForeignKeys)
        {
            if (!LeadsTo(key, to.Table))
            {
                continue;
            }

            var parts = new List<string>();
            for (var index = 0; index < Math.Min(key.Columns.Count, key.TargetColumns.Count); index++)
            {
                parts.Add($"{from.Name}.{naming.Column(key.Columns[index])} = {to.Name}.{naming.Column(key.TargetColumns[index])}");
            }

            if (parts.Count > 0)
            {
                conditions.Add(string.Join(" AND ", parts));
            }
        }
    }
}
