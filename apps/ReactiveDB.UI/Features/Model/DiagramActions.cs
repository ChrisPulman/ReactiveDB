// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Features.Model;

/// <summary>What the user can do with the tables of a diagram.</summary>
/// <param name="pane">Diagram.</param>
internal sealed class DiagramActions(DiagramPane pane)
{
    /// <summary>Reports whether the source can store a relation that starts at a table.</summary>
    /// <param name="box">Referring table.</param>
    /// <returns>Whether the table can be changed.</returns>
    internal bool CanRelate(DiagramBox box) => pane.Subject.Session is { CanImport: true } session
        && (session.Dialect.Features & DialectFeatures.Design) != 0
        && box.Model.Item is { Kind: CatalogKind.Table, IsReadOnly: false };

    /// <summary>Creates the menu of a table, or of the diagram.</summary>
    /// <param name="box">Table, or null.</param>
    /// <param name="column">Column under the pointer, or null.</param>
    /// <returns>Menu entries.</returns>
    internal IReadOnlyList<Control> Menu(DiagramBox? box, string? column) => box is null ? DiagramMenu() : TableMenu(box, column);

    /// <summary>Creates the menu of a table: first the commands of the diagram, then those of the explorer.</summary>
    /// <param name="box">Table.</param>
    /// <param name="column">Column under the pointer, or null.</param>
    /// <returns>Menu entries.</returns>
    private List<Control> TableMenu(DiagramBox box, string? column)
    {
        var (shell, session) = (pane.Subject.Shell, pane.Subject.Session);
        var hasMore = false;
        foreach (var table in pane.Graph!.Neighbors(box.Table))
        {
            hasMore |= pane.Canvas.Scene?.Find(table) is null;
        }

        List<Control> items =
        [
            Build.Command("Add related tables", () => pane.AddRelated(box.Model.Item), hasMore),
            Build.Command("Hide from this diagram", () => pane.Hide(box.Model.Item)),
        ];
        if (CanRelate(box))
        {
            items.Add(Build.Command("New relation…", () => _ = RelationForm.ShowAsync(pane, box, column)));
        }

        items.Add(new Separator());
        items.AddRange(shell.Commands.ContextMenu(new(shell, session, box.Model.Item, shell.Pages.Current)));
        return items;
    }

    /// <summary>Creates the menu of the space between the tables.</summary>
    /// <returns>Menu entries.</returns>
    private List<Control> DiagramMenu() =>
    [
        Build.Command("Choose tables…", () => _ = pane.ChooseAsync()),
        Build.Command("Show all tables", pane.ShowAll),
        Build.Command("Arrange", pane.Arrange),
        Build.Command("Fit", pane.Canvas.Fit),
        new Separator(),
        Build.Command("Save as SVG…", () => _ = DiagramExport.SaveSvgAsync(pane)),
        Build.Command("Save as PNG…", () => _ = DiagramExport.SavePngAsync(pane)),
    ];
}
