// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for a primary or unique key.</summary>
internal static class KeyForm
{
    /// <summary>Whether the key is the primary one.</summary>
    private const string PrimaryField = "primary";

    /// <summary>Text of the title and the button for a new key.</summary>
    private const string Add = "Add key";

    /// <summary>Creates the form.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Key position.</param>
    /// <param name="chosen">Columns to start with.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, int index, string[] chosen)
    {
        var hasPrimary = DesignEdits.IndexOf(table.Keys, static key => key.IsPrimary) >= 0;
        var isNew = index >= table.Keys.Count;
        var key = isNew ? new(null, !hasPrimary, chosen) : table.Keys[index];
        var fields = new List<FormField>();
        if (key.IsPrimary || !hasPrimary)
        {
            fields.Add(FormField.Choice(PrimaryField, "Kind", new("Primary key: identifies each row", true), new("Unique: no two rows have the same values", false)) with { Default = key.IsPrimary });
        }

        fields.Add(FormField.Columns(PartForms.ColumnsField, "Columns", PartForms.Choices(table, key.Columns)) with { IsRequired = true });
        PartForms.AddName(fields, session, key.Name);
        return new(isNew ? Add : "Change key", isNew ? Add : PartForms.Apply, fields, (current, values) => Write(current, index, key, values));
    }

    /// <summary>Changes the key.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Key position.</param>
    /// <param name="key">Key before the change.</param>
    /// <param name="values">Answers.</param>
    /// <returns>The changed table.</returns>
    private static TableModel Write(TableModel table, int index, KeyModel key, FormValues values)
    {
        var isSame = values[PartForms.NameField] is null;
        var isPrimary = values.Flag(PrimaryField);
        var changed = new KeyModel(isSame ? key.Name : PartForms.Optional(values.Text(PartForms.NameField)), isPrimary, values.Columns(PartForms.ColumnsField))
        {
            Method = isPrimary == key.IsPrimary ? key.Method : null,
        };
        var result = table with { Keys = DesignEdits.With(table.Keys, index, changed) };
        return changed.IsPrimary
            ? result with { Columns = SqlList.Map(result.Columns, column => SqlList.Contains(changed.Columns, column.Name) ? column with { Required = true } : column) }
            : result;
    }
}
