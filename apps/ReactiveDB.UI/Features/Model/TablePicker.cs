// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Chooses tables from a list that can be filtered. The list is virtualized, so thousands of tables stay fast.</summary>
internal sealed class TablePicker : UserControl
{
    /// <summary>Height of the list.</summary>
    private const double ListHeight = 260;

    /// <summary>Tables of the source.</summary>
    private readonly ModelGraph _graph;

    /// <summary>All tables.</summary>
    private readonly List<PickerEntry> _entries = [];

    /// <summary>Text that filters the list.</summary>
    private readonly TextBox _filter = new() { PlaceholderText = "Filter the list" };

    /// <summary>Filtered tables.</summary>
    private readonly ListBox _list = new() { Height = ListHeight, BorderThickness = new(1) };

    /// <summary>Number of chosen tables.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Tables that match the filter.</summary>
    private List<PickerEntry> _visible = [];

    /// <summary>Initializes a new instance of the <see cref="TablePicker"/> class.</summary>
    /// <param name="graph">Tables of the source.</param>
    /// <param name="chosen">Chosen tables.</param>
    private TablePicker(ModelGraph graph, SortedSet<int> chosen)
    {
        _graph = graph;
        for (var index = 0; index < graph.Tables.Count; index++)
        {
            var item = graph.Tables[index].Item;
            var kind = item.Kind is CatalogKind.View ? "view" : StatusText.Count(graph.Neighbors(index).Count, "related table");
            _entries.Add(new(index, item.Name, item.Schema is { } schema ? $"{schema}, {kind}" : kind, chosen.Contains(index)));
        }

        _list.Classes.Add(AppStyles.Dense);
        _list.ItemTemplate = new FuncDataTemplate<PickerEntry>((entry, _) => entry is null ? new Panel() : CreateRow(entry));
        _list.AddHandler(KeyDownEvent, OnListKey, RoutingStrategies.Tunnel);
        _filter.TextChanged += (_, _) => Filter();
        _filter.KeyDown += OnFilterKey;
        AutomationProperties.SetName(_filter, "Filter the list");
        AutomationProperties.SetName(_list, "Tables");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _ = Build.Paint(_list, BorderBrushProperty, Palette.Border);
        _ = Build.Paint(_list, BackgroundProperty, Palette.Surface);
        var buttons = Build.Row(
            Build.Action("All", "Choose every table in the list", () => Check(static _ => true)),
            Build.Action("None", "Choose no table in the list", () => Check(static _ => false)),
            Build.Action("Add related", "Choose the tables that are related to the chosen ones", AddRelated),
            _status);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([_filter, _list, buttons]);
        Content = layout;
        Filter();
    }

    /// <summary>Lets the user choose tables.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="graph">Tables of the source.</param>
    /// <param name="chosen">Tables that are chosen at first.</param>
    /// <returns>Positions in the graph, or null when the dialog was canceled.</returns>
    internal static async Task<SortedSet<int>?> ChooseAsync(AppShell shell, ModelGraph graph, SortedSet<int> chosen)
    {
        var picker = new TablePicker(graph, chosen);
        var options = new DialogOptions { Start = () => _ = picker._filter.Focus() };
        return await shell.Dialogs.ShowAsync("Tables of the diagram", picker, "Show", static (_, _) => Task.CompletedTask, options) ? picker.Chosen() : null;
    }

    /// <summary>Lists the chosen tables.</summary>
    /// <returns>Positions in the graph.</returns>
    private SortedSet<int> Chosen()
    {
        var chosen = new SortedSet<int>();
        foreach (var entry in _entries)
        {
            if (entry.IsChecked)
            {
                _ = chosen.Add(entry.Table);
            }
        }

        return chosen;
    }

    /// <summary>Creates a row.</summary>
    /// <param name="entry">Table.</param>
    /// <returns>The row.</returns>
    private DockPanel CreateRow(PickerEntry entry)
    {
        var check = new CheckBox { Content = entry.Name.Replace("_", "__", StringComparison.Ordinal), IsChecked = entry.IsChecked, IsTabStop = false, Focusable = false, MinHeight = 0 };
        check.IsCheckedChanged += (_, _) =>
        {
            entry.IsChecked = check.IsChecked is true;
            Count();
        };
        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        row.Children.Add(Build.Docked(Build.Label(entry.Detail, Palette.Muted), Dock.Right));
        row.Children.Add(check);
        return row;
    }

    /// <summary>Lists the tables that match the filter.</summary>
    private void Filter()
    {
        var text = _filter.Text?.Trim() ?? string.Empty;
        _visible = _entries.FindAll(entry => entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase));
        _list.ItemsSource = _visible;
        _list.SelectedIndex = _visible.Count == 0 ? -1 : 0;
        Count();
    }

    /// <summary>Shows how many tables are chosen.</summary>
    private void Count()
    {
        var count = 0;
        foreach (var entry in _entries)
        {
            count += entry.IsChecked ? 1 : 0;
        }

        _status.Text = $"{count.ToString("N0", CultureInfo.CurrentCulture)} of {_entries.Count.ToString("N0", CultureInfo.CurrentCulture)} chosen";
    }

    /// <summary>Chooses or clears the listed tables.</summary>
    /// <param name="choose">Tells whether a table is chosen.</param>
    private void Check(Func<PickerEntry, bool> choose)
    {
        foreach (var entry in _visible)
        {
            entry.IsChecked = choose(entry);
        }

        Rebuild(_list.SelectedIndex);
    }

    /// <summary>Chooses the tables that are related to the chosen ones.</summary>
    private void AddRelated()
    {
        foreach (var table in Chosen())
        {
            foreach (var related in _graph.Neighbors(table))
            {
                _entries[related].IsChecked = true;
            }
        }

        Rebuild(_list.SelectedIndex);
    }

    /// <summary>Shows changed rows again.</summary>
    /// <param name="selected">Current row.</param>
    private void Rebuild(int selected)
    {
        // Replaced rows lose the keyboard at once.
        var focused = FocusFinder.IsWithin(_list);
        _list.ItemsSource = null;
        _list.ItemsSource = _visible;
        _list.SelectedIndex = selected;
        Count();
        if (!focused || selected < 0)
        {
            return;
        }

        _list.ScrollIntoView(selected);
        UpdateLayout();
        _ = _list.ContainerFromIndex(selected)?.Focus();
    }

    /// <summary>Moves from the filter to the list.</summary>
    /// <param name="sender">Filter.</param>
    /// <param name="e">Key details.</param>
    private void OnFilterKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Down || _visible.Count == 0)
        {
            return;
        }

        _ = _list.ContainerFromIndex(Math.Max(0, _list.SelectedIndex))?.Focus();
        e.Handled = true;
    }

    /// <summary>Chooses the current table with the keyboard.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Space || _list.SelectedItem is not PickerEntry entry)
        {
            return;
        }

        entry.IsChecked = !entry.IsChecked;
        Rebuild(_list.SelectedIndex);
        e.Handled = true;
    }
}
