// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Creates the menus of the cells, rows and column names of a table.</summary>
/// <param name="section">Rows.</param>
/// <param name="buttons">Creates items for registered commands.</param>
internal sealed class TableMenus(DataSection section, CommandButtons buttons)
{
    /// <summary>Creates the commands of a place. The grid adds copying, finding and the widths.</summary>
    /// <param name="target">Place.</param>
    /// <returns>The items.</returns>
    internal IReadOnlyList<Control> Create(GridTarget target) => target.Kind switch
    {
        GridTargetKind.Header => CreateHeader(target.Column),
        GridTargetKind.Row => CreateRow(),
        _ => CreateCell(),
    };

    /// <summary>Runs an action after the menu has closed, so that the menu does not take the keyboard back.</summary>
    /// <param name="action">Action.</param>
    /// <returns>The click handler.</returns>
    private static Action Later(Action action) => () => Dispatcher.UIThread.Post(action, DispatcherPriority.Input);

    /// <summary>Creates the commands of a column.</summary>
    /// <param name="column">Column of the table.</param>
    /// <returns>The items.</returns>
    private List<Control> CreateHeader(int column)
    {
        var name = section.Rows?.Table.Columns[column].Name;
        bool? present = null;
        foreach (var key in section.Arrangement.Sort)
        {
            present = key.Column == name ? key.Descending : present;
        }

        return
        [
            Build.Command("Sort ascending", Later(() => section.Sort(column, false, false)), present is not false),
            Build.Command("Sort descending", Later(() => section.Sort(column, true, false)), present is not true),
            Build.Command("Add to the order", Later(() => section.Sort(column, false, true)), present is null && section.Arrangement.Sort.Count != 0),
            Build.Command("Remove from the order", Later(() => section.Sort(column, null, true)), present is not null),
            new Separator(),
            Build.Command("Filter this column…", Later(() => section.AddFilter(column))),
            .. buttons.Menu(TableCommandIds.Columns),
        ];
    }

    /// <summary>Creates the commands of a row number.</summary>
    /// <returns>The items.</returns>
    private List<Control> CreateRow()
    {
        var items = buttons.Menu(
            TableCommandIds.Form,
            string.Empty,
            TableCommandIds.Add,
            TableCommandIds.Duplicate,
            TableCommandIds.Delete,
            TableCommandIds.Revert,
            TableCommandIds.Paste);
        AddLinks(items);
        return items;
    }

    /// <summary>Creates the commands of a cell.</summary>
    /// <returns>The items.</returns>
    private List<Control> CreateCell()
    {
        var items = buttons.Menu(TableCommandIds.OpenValue, TableCommandIds.Form, string.Empty, TableCommandIds.FilterValue, TableCommandIds.ExcludeValue);
        AddLinks(items);
        var changes = buttons.Menu(
            TableCommandIds.SetNull,
            TableCommandIds.SetDefault,
            TableCommandIds.FillDown,
            TableCommandIds.Paste,
            TableCommandIds.Revert,
            string.Empty,
            TableCommandIds.Add,
            TableCommandIds.Duplicate,
            TableCommandIds.Delete);
        if (changes.Count != 0)
        {
            items.Add(new Separator());
            items.AddRange(changes);
        }

        return items;
    }

    /// <summary>Adds the related rows.</summary>
    /// <param name="items">Menu.</param>
    private void AddLinks(List<Control> items)
    {
        var outgoing = section.Outgoing();
        var incoming = section.Incoming();
        if (outgoing.Count + incoming.Count == 0)
        {
            return;
        }

        items.Add(new Separator());
        foreach (var (title, links) in (ReadOnlySpan<(string Title, List<RowLink> Links)>)[("Go to referenced row", outgoing), ("Rows that refer to this row", incoming)])
        {
            if (links.Count == 0)
            {
                continue;
            }

            var group = new MenuItem { Header = title };
            foreach (var link in links)
            {
                _ = group.Items.Add(Build.Command(link.Title.Replace("_", "__", StringComparison.Ordinal), Later(() => section.Follow(link))));
            }

            items.Add(group);
        }
    }
}
