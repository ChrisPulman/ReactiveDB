// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Adds or changes one part of a table without opening its structure.</summary>
internal static class PartDialog
{
    /// <summary>Asks for the part and stores it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="owner">Table or view.</param>
    /// <param name="part">Kind of part.</param>
    /// <param name="item">Stored part, or null for a new one.</param>
    /// <param name="chosen">Columns that a new part starts with.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(AppShell shell, IDataSession session, CatalogItem owner, DesignPart part, CatalogItem? item, params string[] chosen)
    {
        var (_, table) = await shell.Work.RunAsync($"Reading {owner.Name}", token => session.DescribeAsync(owner, token).AsTask());
        if (table is null)
        {
            return;
        }

        var line = item is null ? new DesignLine(part, int.MaxValue) : PartEdits.Find(table, item);
        if (line is null || DesignAccess.Reason(session, table.Item) is not null)
        {
            await shell.Dialogs.MessageAsync(owner.Name, DesignAccess.Reason(session, table.Item) ?? $"{item!.Name} no longer exists. Refresh the explorer.");
            return;
        }

        var form = PartForms.Create(session, table, line, chosen);
        var title = $"{form.Title} {(item is null ? "to" : "of")} {owner.Name}";
        _ = await new ObjectForm(session, title, item is null ? form.Action : $"Change {DesignText.Kind(item)}", form.Fields, Write)
        {
            Text = form.Text,
            IsWide = form.IsWide,
            Before = table.Item,
            Done = _ => $"Changed {owner.Name}.",
        }.ShowAsync(shell);

        IReadOnlyList<DesignStep> Write(FormValues values) => DesignSteps.Write(session.Dialect, table, form.Apply(table, values), []);
    }
}
