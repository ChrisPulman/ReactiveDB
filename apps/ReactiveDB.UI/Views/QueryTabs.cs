// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>Open SQL editors.</summary>
internal sealed class QueryTabs : UserControl
{
    /// <summary>Title text size.</summary>
    private const double TitleSize = 13;

    /// <summary>Tab strip and content.</summary>
    private readonly TabControl _tabs = new() { Padding = default };

    /// <summary>Guidance shown without editors.</summary>
    private readonly StackPanel _empty = new() { Spacing = Build.Gap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Next number for an untitled query.</summary>
    private int _number;

    /// <summary>Gets the active editor.</summary>
    internal QueryView? Current => (_tabs.SelectedItem as TabItem)?.Content as QueryView;

    /// <summary>Creates the tabs.</summary>
    /// <param name="guidance">Controls shown while no editor is open.</param>
    /// <returns>The control.</returns>
    internal static QueryTabs Create(params Control[] guidance)
    {
        var view = new QueryTabs();
        view._empty.Children.AddRange(guidance);
        var layout = new Panel();
        layout.Children.AddRange([view._tabs, view._empty]);
        view.Content = layout;
        view._tabs.IsVisible = false;
        return view;
    }

    /// <summary>Adds and activates an editor.</summary>
    /// <param name="view">Editor owned by the tab.</param>
    /// <param name="title">Tab title, or null for a numbered query.</param>
    internal void Add(QueryView view, string? title)
    {
        _number += title is null ? 1 : 0;
        var tab = new TabItem { Content = view };
        var name = Build.Label(title ?? $"Query {_number}");
        name.FontSize = TitleSize;
        var source = Build.Label(view.Session.Name, Palette.Muted);
        source.FontSize = TitleSize - 1;
        tab.Header = Build.Row(name, source, Build.IconAction(Icons.Close, $"Close {name.Text}", () => _ = CloseAsync(tab)));
        _ = _tabs.Items.Add(tab);
        _tabs.SelectedItem = tab;
        Arrange();
        view.FocusEditor();
    }

    /// <summary>Closes the active editor.</summary>
    /// <returns>Completion of any running query.</returns>
    internal Task CloseCurrentAsync() => _tabs.SelectedItem is TabItem tab ? CloseAsync(tab) : Task.CompletedTask;

    /// <summary>Closes the editors of a source, or every editor.</summary>
    /// <param name="session">Source, or null for all.</param>
    /// <returns>Completion of running queries.</returns>
    internal async Task CloseAsync(IDataSession? session)
    {
        for (var index = _tabs.Items.Count - 1; index >= 0; index--)
        {
            if (_tabs.Items[index] is TabItem { Content: QueryView view } tab && (session is null || ReferenceEquals(view.Session, session)))
            {
                await CloseAsync(tab);
            }
        }
    }

    /// <summary>Closes a tab at once, then waits for its query.</summary>
    /// <param name="tab">Tab.</param>
    /// <returns>Completion of the query.</returns>
    private async Task CloseAsync(TabItem tab)
    {
        _ = _tabs.Items.Remove(tab);
        Arrange();
        if (tab.Content is QueryView view)
        {
            await view.DisposeAsync();
        }
    }

    /// <summary>Shows guidance when no editor is open.</summary>
    private void Arrange()
    {
        _tabs.IsVisible = _tabs.Items.Count != 0;
        _empty.IsVisible = !_tabs.IsVisible;
    }
}
