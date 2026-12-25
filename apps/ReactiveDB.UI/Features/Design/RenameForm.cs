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
        var name = item.Name;
        var form = new ObjectForm(session, $"Rename {DesignText.Kind(item)} {item.Name}", "Rename", [field], Write)
        {
            Text = $"{rows}{plan.Warning}".TrimEnd(),
            Before = isPart ? plan.Table!.Item : item,
            After = values => isPart ? plan.Table!.Item : item with { Name = Name(values) },
            Done = values => $"Renamed {item.Name} to {Name(values)}.",
        };
        var isSelected = IsSelected(shell, session, item);
        if (await form.ShowAsync(shell) is null)
        {
            return;
        }

        var renamed = item with { Name = name, Schema = item.Kind is CatalogKind.Schema ? name : item.Schema };
        if (isPart)
        {
            await DesignChange.FollowAsync(shell, session, item, renamed);
        }

        if (isSelected)
        {
            shell.Explorer.Select(session, renamed);
        }

        IReadOnlyList<DesignStep> Write(FormValues values)
        {
            name = Name(values);
            return plan.Write(name);
        }
    }

    /// <summary>Reports whether an entry is selected in the explorer.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsSelected(AppShell shell, IDataSession session, CatalogItem item) =>
        shell.Explorer.Selected is { Item: { } selected } node && ReferenceEquals(node.Session, session) && DesignCatalog.IsSame(selected, item);

    /// <summary>Reads the new name.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>The name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Name(FormValues values) => values.Text(PlaceFields.NameField).Trim();
}
