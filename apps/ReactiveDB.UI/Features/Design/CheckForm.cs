// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for a condition that every row has to meet.</summary>
internal static class CheckForm
{
    /// <summary>Text of the title and the button for a new check.</summary>
    private const string Add = "Add check";

    /// <summary>Creates the form.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Check position.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, int index)
    {
        var isNew = index >= table.Checks.Count;
        var check = isNew ? new(null, string.Empty) : table.Checks[index];
        var condition = FormField.MultiLine(PartForms.TextField, "Condition", check.Expression) with
        {
            IsRequired = true,
            Placeholder = "price > 0",
            Help = $"Every row has to meet it. Columns: {Names(table)}",
        };
        var fields = new List<FormField> { condition };
        PartForms.AddName(fields, session, check.Name);
        return new(isNew ? Add : "Change check", isNew ? Add : PartForms.Apply, fields, (current, values) =>
        {
            var changed = new CheckModel(PartForms.Optional(values.Text(PartForms.NameField)), values.Text(PartForms.TextField).Trim());
            return current with { Checks = DesignEdits.With(current.Checks, index, changed) };
        });
    }

    /// <summary>Lists the first columns of a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The names.</returns>
    private static string Names(TableModel table)
    {
        var names = new List<string>(table.Columns.Count);
        foreach (var column in table.Columns)
        {
            if (!string.IsNullOrWhiteSpace(column.Name))
            {
                names.Add(column.Name);
            }
        }

        return Counts.List(names);
    }
}
