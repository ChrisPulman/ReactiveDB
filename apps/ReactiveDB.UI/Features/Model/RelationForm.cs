// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Creates a relation between two tables after the user has reviewed it.</summary>
/// <param name="session">Source.</param>
/// <param name="child">Referring table.</param>
/// <param name="parent">Referenced table.</param>
internal sealed class RelationForm(IDataSession session, TableModel child, TableModel parent)
{
    /// <summary>Field of the referenced table.</summary>
    private const string TargetField = "target";

    /// <summary>Field of the referenced key.</summary>
    private const string KeyField = "key";

    /// <summary>Field of the name.</summary>
    private const string NameField = "name";

    /// <summary>Field of the delete action.</summary>
    private const string DeleteField = "delete";

    /// <summary>Field of the update action.</summary>
    private const string UpdateField = "update";

    /// <summary>Default action of every source.</summary>
    private const string NoAction = "NO ACTION";

    /// <summary>Creates a relation that the user drew.</summary>
    /// <param name="pane">Diagram.</param>
    /// <param name="drop">Tables and columns.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(DiagramPane pane, DiagramDrop drop)
    {
        var (shell, session) = (pane.Subject.Shell, pane.Subject.Session);
        try
        {
            var catalog = session.Catalog!;
            var (succeeded, (child, parent)) = await shell.Work.RunAsync(new($"Reading {drop.From.Title} and {drop.To.Title}"), async (_, token) => (
                await catalog.DescribeAsync(drop.From.Model.Item, token).ConfigureAwait(false),
                await catalog.DescribeAsync(drop.To.Model.Item, token).ConfigureAwait(false)));
            if (!succeeded)
            {
                return;
            }

            if (parent.Keys.Count == 0)
            {
                await shell.Dialogs.MessageAsync(
                    $"{parent.Item.Name} has no key",
                    $"A relation points to a primary key or a unique constraint. Add one to {parent.Item.Name} first, then draw the relation again.");
                return;
            }

            var form = new RelationForm(session, child, parent).Create(drop.Column, drop.Target);
            if (await FormDialog.ShowAsync(shell, form) is null)
            {
                return;
            }

            shell.Work.Report($"{child.Item.Name} now refers to {parent.Item.Name}.");
            await Task.WhenAll(shell.RefreshAsync(session), pane.LoadAsync());
        }
        catch (Exception error)
        {
            shell.Work.Report(error);
        }
    }

    /// <summary>Asks for the referenced table, and then creates a relation with the keyboard.</summary>
    /// <param name="pane">Diagram.</param>
    /// <param name="box">Referring table.</param>
    /// <param name="column">Referring column, or null.</param>
    /// <returns>Completion of the dialogs.</returns>
    internal static async Task ShowAsync(DiagramPane pane, DiagramBox box, string? column)
    {
        var choices = new List<FormChoice>();
        foreach (var other in pane.Canvas.Scene!.Boxes)
        {
            if (other.Model.Keys.Count != 0)
            {
                choices.Add(new(other.Title, other));
            }
        }

        choices.Sort(static (left, right) => string.Compare(left.Text, right.Text, StringComparison.CurrentCultureIgnoreCase));
        if (choices.Count == 0)
        {
            await pane.Subject.Shell.Dialogs.MessageAsync("No table has a key", "A relation points to a primary key or a unique constraint. Add one to the other table first.");
            return;
        }

        var form = new FormSpec($"New relation of {box.Title}", "Next", [FormField.Choice(TargetField, "Refers to", [.. choices])]) { Text = "Only tables of this diagram with a key are listed." };
        if (await FormDialog.ShowAsync(pane.Subject.Shell, form) is { } values && values.Choice<DiagramBox>(TargetField) is { } target)
        {
            await ShowAsync(pane, new(box, column ?? string.Empty, target, null));
        }
    }

    /// <summary>Describes the dialog.</summary>
    /// <param name="column">Referring column that the user chose, or an empty string.</param>
    /// <param name="target">Referenced column that the user chose, or null.</param>
    /// <returns>The form.</returns>
    internal FormSpec Create(string column, string? target)
    {
        var chosen = ChooseKey(target);
        var fields = new List<FormField>();
        var keys = new FormChoice[parent.Keys.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            keys[index] = new($"{string.Join(", ", parent.Keys[index].Columns)} ({(parent.Keys[index].IsPrimary ? "primary key" : "unique")})", index);
        }

        fields.Add(FormField.Choice(KeyField, $"Key of {parent.Item.Name}", keys) with { Default = chosen });
        for (var key = 0; key < keys.Length; key++)
        {
            AddColumns(fields, key, key == chosen ? column : string.Empty);
        }

        var features = session.Dialect.Features;
        if ((features & DialectFeatures.NamedChecks) != 0)
        {
            fields.Add(FormField.Text(NameField, "Name", $"fk_{child.Item.Name}_{parent.Item.Name}"));
        }

        if ((features & DialectFeatures.ReferenceActions) != 0)
        {
            fields.Add(FormField.Choice(DeleteField, "When a referenced row is deleted", Actions("Delete the referring rows too")));
            fields.Add(FormField.Choice(UpdateField, "When a referenced key changes", Actions("Change the referring rows too")));
        }

        var rule = $"Every value in the chosen column of {child.Item.Name} must then exist in {parent.Item.Name}.";
        return new($"Relate {child.Item.Name} to {parent.Item.Name}", "Create relation", fields)
        {
            Text = IsMissing(target)
                ? $"{target} is not a key of {parent.Item.Name}, so the relation uses its key. {rule}"
                : rule,
            Session = session,
            Sql = values => session.Dialect.Script(Steps(values)),
            Loss = State.WorkRequest.Repeat,
            Submit = (values, progress, token) =>
            {
                progress.Report(new("Creating the relation"));
                return SchemaChange.RunAsync(session, Steps(values), token);
            },
        };
    }

    /// <summary>Lists what a source can do with referring rows.</summary>
    /// <param name="cascade">What happens to them when they follow the referenced row.</param>
    /// <returns>Choices with the statement text as their value.</returns>
    private static FormChoice[] Actions(string cascade) =>
    [
        new("Refuse the change", NoAction),
        new(cascade, "CASCADE"),
        new("Clear the reference", "SET NULL"),
        new("Use the default value", "SET DEFAULT"),
    ];

    /// <summary>Names the field of a referring column.</summary>
    /// <param name="key">Position of the key.</param>
    /// <param name="column">Position of the column in the key.</param>
    /// <returns>The field identifier.</returns>
    private static string FieldOf(int key, int column) => $"column{key}-{column}";

    /// <summary>Reports whether a chosen column cannot be referenced alone.</summary>
    /// <param name="target">Referenced column, or null.</param>
    /// <returns>Whether no key contains it.</returns>
    private bool IsMissing(string? target)
    {
        if (target is null)
        {
            return false;
        }

        foreach (var key in parent.Keys)
        {
            if (NameList.Contains(key.Columns, target))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Selects the key that fits a chosen column best.</summary>
    /// <param name="target">Referenced column, or null.</param>
    /// <returns>Position of the key.</returns>
    private int ChooseKey(string? target)
    {
        var chosen = 0;
        for (var index = parent.Keys.Count - 1; index >= 0; index--)
        {
            chosen = target is not null && parent.Keys[index].Columns is [var only] && only == target ? index : chosen;
        }

        return chosen;
    }

    /// <summary>Adds a field for every column of a key. They are visible while that key is chosen.</summary>
    /// <param name="fields">Destination.</param>
    /// <param name="key">Position of the key.</param>
    /// <param name="column">Referring column of the first field, or an empty string.</param>
    private void AddColumns(List<FormField> fields, int key, string column)
    {
        var choices = new FormChoice[child.Columns.Count];
        for (var index = 0; index < choices.Length; index++)
        {
            choices[index] = new(child.Columns[index].Name, null, child.Columns[index].Type);
        }

        var targets = parent.Keys[key].Columns;
        for (var index = 0; index < targets.Count; index++)
        {
            var same = Match(targets[index]);
            fields.Add(FormField.Choice(FieldOf(key, index), $"Column that holds {parent.Item.Name}.{targets[index]}", choices) with
            {
                Default = column.Length != 0 && (index == 0 || same is null) ? column : same,
                IsVisible = values => values.Choice<int>(KeyField) == key,
            });
        }
    }

    /// <summary>
    /// Finds the column that probably holds a referenced value. The key of the referring table itself, such as id, is only the last resort,
    /// because it has the same name in most tables.
    /// </summary>
    /// <param name="target">Referenced column.</param>
    /// <returns>Column name, or null.</returns>
    private string? Match(string target)
    {
        var (table, single) = (parent.Item.Name, CSharpNames.Singular(parent.Item.Name));
        foreach (var name in (string[])[$"{single}_{target}", $"{table}_{target}", $"{single}{target}", $"{table}{target}"])
        {
            if (Named(name) is { } column)
            {
                return column;
            }
        }

        var same = Named(target);
        return same is not null && !same.StartsWith(single, StringComparison.OrdinalIgnoreCase) && IsOwnKey(same) ? Free(target) ?? same : same;
    }

    /// <summary>Reports whether a column alone identifies the rows of the referring table.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Whether it does.</returns>
    private bool IsOwnKey(string name)
    {
        foreach (var key in child.Keys)
        {
            if (key.IsPrimary && key.Columns is [var only] && only == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds a column of the referring table.</summary>
    /// <param name="name">Name in any letter case.</param>
    /// <returns>Its exact name, or null.</returns>
    private string? Named(string name)
    {
        foreach (var column in child.Columns)
        {
            if (column.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return column.Name;
            }
        }

        return null;
    }

    /// <summary>Finds the first column with the type of a referenced one that belongs to no key and refers to nothing yet.</summary>
    /// <param name="target">Referenced column.</param>
    /// <returns>Column name, or null.</returns>
    private string? Free(string target)
    {
        var type = parent.Column(target)?.Type;
        foreach (var column in child.Columns)
        {
            var isFree = !Array.Exists([.. child.Keys], key => SqlList.Contains(key.Columns, column.Name)) && !Array.Exists([.. child.ForeignKeys], key => SqlList.Contains(key.Columns, column.Name));
            if (isFree && column.Type.Equals(type, StringComparison.OrdinalIgnoreCase))
            {
                return column.Name;
            }
        }

        return null;
    }

    /// <summary>Writes the change.</summary>
    /// <param name="values">Present values.</param>
    /// <returns>Statements.</returns>
    private IReadOnlyList<DesignStep> Steps(FormValues values)
    {
        var key = values.Choice<int>(KeyField);
        var targets = parent.Keys[key].Columns;
        var columns = new string[targets.Count];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = values.Text(FieldOf(key, index));
        }

        var relation = new ForeignKeyModel(values.Text(NameField) is { Length: > 0 } name ? name : null, columns, parent.Item, targets, Action(DeleteField), Action(UpdateField));
        var stored = new ColumnModel[child.Columns.Count];
        for (var index = 0; index < stored.Length; index++)
        {
            stored[index] = child.Columns[index] with { Original = child.Columns[index].Name };
        }

        return session.Dialect.Alter(child, child with { Columns = stored, ForeignKeys = [.. child.ForeignKeys, relation] });

        string? Action(string field) => values.Choice<string>(field) is { } action && action != NoAction ? action : null;
    }
}
