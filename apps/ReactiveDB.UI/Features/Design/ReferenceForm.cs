// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for a reference to another table.</summary>
internal static class ReferenceForm
{
    /// <summary>Other table.</summary>
    private const string TargetField = "target";

    /// <summary>Columns of the other table.</summary>
    private const string TargetColumnsField = "target-columns";

    /// <summary>Action when the other row is deleted.</summary>
    private const string DeleteField = "delete";

    /// <summary>Action when the other row changes.</summary>
    private const string UpdateField = "update";

    /// <summary>Text of the title and the button for a new reference.</summary>
    private const string Add = "Add reference";

    /// <summary>Creates the form.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="index">Reference position.</param>
    /// <param name="chosen">Columns to start with.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, int index, string[] chosen)
    {
        var isNew = index >= table.ForeignKeys.Count;
        var key = isNew ? null : table.ForeignKeys[index];
        var fields = new List<FormField>
        {
            FormField.Columns(PartForms.ColumnsField, "Columns of this table", PartForms.Choices(table, key?.Columns ?? chosen)) with { IsRequired = true },
            FormField.Choice(TargetField, "Other table") with
            {
                IsRequired = true,
                Placeholder = "Choose a table",
                Load = async (_, token) => await LoadTablesAsync(session, table, key?.Target, token).ConfigureAwait(false),
            },
            FormField.Columns(TargetColumnsField, "Columns there, in the same order") with
            {
                DependsOn = [TargetField],
                IsRequired = true,
                Load = async (values, token) => await LoadColumnsAsync(session, table, key, values.Choice<CatalogItem>(TargetField), token).ConfigureAwait(false),
                Help = "Usually the primary key of the other table.",
                Validate = static values => values.Columns(PartForms.ColumnsField).Count == values.Columns(TargetColumnsField).Count ? null : "Select as many columns as in this table.",
            },
        };
        if ((session.Dialect.Features & DialectFeatures.ReferenceActions) != 0)
        {
            fields.Add(Actions(DeleteField, "When the other row is deleted", "Delete these rows too", key?.OnDelete));
            fields.Add(Actions(UpdateField, "When the values there change", "Change these values too", key?.OnUpdate));
        }

        PartForms.AddName(fields, session, key?.Name);
        const string text = "A reference makes sure that the values exist in another table, such as the customer of an order.";
        return new(isNew ? Add : "Change reference", isNew ? Add : PartForms.Apply, fields, (current, values) => Write(current, index, values)) { Text = text };
    }

    /// <summary>Changes the reference.</summary>
    /// <param name="table">Table.</param>
    /// <param name="index">Reference position.</param>
    /// <param name="values">Answers.</param>
    /// <returns>The changed table.</returns>
    /// <exception cref="InputException">No other table is chosen.</exception>
    private static TableModel Write(TableModel table, int index, FormValues values)
    {
        var target = values.Choice<CatalogItem>(TargetField) ?? throw new InputException("Choose the other table.");
        var changed = new ForeignKeyModel(
            PartForms.Optional(values.Text(PartForms.NameField)),
            values.Columns(PartForms.ColumnsField),
            target,
            values.Columns(TargetColumnsField),
            PartForms.Optional(values.Text(DeleteField)),
            PartForms.Optional(values.Text(UpdateField)));
        return table with { ForeignKeys = DesignEdits.With(table.ForeignKeys, index, changed) };
    }

    /// <summary>Asks what happens to rows when the row that they refer to goes away or changes.</summary>
    /// <param name="id">Field.</param>
    /// <param name="label">Question.</param>
    /// <param name="cascade">Text for making the same change.</param>
    /// <param name="current">Current action, or null.</param>
    /// <returns>The field.</returns>
    private static FormField Actions(string id, string label, string cascade, string? current)
    {
        var action = current?.ToUpperInvariant() is { } known and not ("NO ACTION" or "RESTRICT") ? known : string.Empty;
        return FormField.Choice(
            id,
            label,
            new("Refuse it while rows refer to it", string.Empty),
            new(cascade, "CASCADE"),
            new("Clear these values", "SET NULL"),
            new("Use the default value", "SET DEFAULT")) with { Default = action };
    }

    /// <summary>Lists the tables that a reference can point to.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table that is being designed.</param>
    /// <param name="current">Current target, or null.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The choices with the current target first.</returns>
    private static async Task<IReadOnlyList<FormChoice>> LoadTablesAsync(IDataSession session, TableModel table, CatalogItem? current, CancellationToken cancellationToken)
    {
        var items = await DesignCatalog.RelationsAsync(session, table.Item, static item => item.Kind is CatalogKind.Table, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice>(items.Count + 1);
        var hasSelf = table.Item.Name.Length == 0;
        foreach (var item in items)
        {
            hasSelf |= IsSame(item, table.Item, table);
            var isCurrent = current is not null && IsSame(item, current, table);
            choices.Insert(isCurrent ? 0 : choices.Count, new(PartText.Name(item, table.Item.Schema), new CatalogItem(CatalogKind.Table, item.Name, item.Schema, null, item.Database)));
        }

        if (!hasSelf)
        {
            choices.Add(new($"{table.Item.Name} (this table)", table.Item));
        }

        return choices;
    }

    /// <summary>Lists the columns of the referenced table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table that is being designed.</param>
    /// <param name="key">Current reference, or null.</param>
    /// <param name="target">Chosen table, or null.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The choices with the key selected.</returns>
    private static async Task<IReadOnlyList<FormChoice>> LoadColumnsAsync(IDataSession session, TableModel table, ForeignKeyModel? key, CatalogItem? target, CancellationToken cancellationToken)
    {
        if (target is null)
        {
            return [];
        }

        var other = IsSame(target, table.Item, table) ? table : await session.DescribeAsync(target, cancellationToken).ConfigureAwait(false);
        return PartForms.Choices(other, key is { TargetColumns.Count: > 0 } && IsSame(target, key.Target, table) ? key.TargetColumns : other.RowKey);
    }

    /// <summary>Reports whether an entry is a referenced table.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="target">Referenced table, perhaps without a schema.</param>
    /// <param name="table">Table with the reference.</param>
    /// <returns>Whether name and schema match.</returns>
    private static bool IsSame(CatalogItem item, CatalogItem target, TableModel table) => item.Name == target.Name && item.Schema == (target.Schema ?? table.Item.Schema);
}
