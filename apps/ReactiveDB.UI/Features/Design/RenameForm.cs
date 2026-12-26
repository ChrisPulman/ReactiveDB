// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Changes the name of an entry.</summary>
internal static class RenameForm
{
    /// <summary>Asks for the new name.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Item!);
        var (_, plan) = await shell.Work.RunAsync($"Checking {item.Name}", token => RenamePlan.CreateAsync(session, item, token));
        if (plan is null)
        {
            return;
        }

        var isPart = plan.Table is not null && !item.IsRelation;
        var rows = plan.Table is { Item.Kind: CatalogKind.Table } && !isPart ? "All rows stay as they are. " : string.Empty;
        var field = FormField.Text(PlaceFields.NameField, "New name", item.Name) with
        {
            IsRequired = true,
            Validate = values => Name(values) == item.Name ? $"{item.Name} is the present name. Enter another one." : null,
        };
        var form = new ObjectForm(session, $"Rename {DesignText.Kind(item)} {item.Name}", "Rename", [field], values => plan.Write(Name(values)))
        {
            Text = $"{rows}{plan.Warning}".TrimEnd(),
            Before = isPart ? plan.Table!.Item : item,
            After = values => isPart ? plan.Table!.Item : Renamed(values),
            RenamedPart = isPart ? values => (item, Renamed(values)) : null,
            Done = values => $"Renamed {item.Name} to {Name(values)}.",
        };
        _ = await form.ShowAsync(shell);

        CatalogItem Renamed(FormValues values)
        {
            var name = Name(values);
            return item with { Name = name, Schema = item.Kind is CatalogKind.Schema ? name : item.Schema };
        }
    }

    /// <summary>Reads the new name.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>The name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Name(FormValues values) => values.Text(PlaceFields.NameField).Trim();
}
