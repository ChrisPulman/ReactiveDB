// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Selects columns and their order. The list is virtualized, so wide tables stay fast, and a long list can be searched.</summary>
internal sealed class ColumnPicker : UserControl
{
    /// <summary>Largest height of the list.</summary>
    private const double ListHeight = 260;

    /// <summary>Number of columns from which a search helps.</summary>
    private const int SearchedColumns = 12;

    /// <summary>All columns in order.</summary>
    private readonly List<ColumnEntry> _all = [];

    /// <summary>Columns that contain the search text.</summary>
    private readonly AvaloniaList<ColumnEntry> _entries = [];

    /// <summary>Search text.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Find a column", IsVisible = false };

    /// <summary>Tells that there is nothing to select.</summary>
    private readonly TextBlock _nothing = Build.Label("Nothing to select", Palette.Muted);

    /// <summary>Buttons below the list.</summary>
    private readonly StackPanel _buttons;

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { MaxHeight = ListHeight, BorderThickness = new(1) };

    /// <summary>Called after a change by the user.</summary>
    private readonly Action _changed;

    /// <summary>Columns that were offered last. Their marks return when nothing is offered for a while, for example because a read has failed.</summary>
    private Dictionary<string, ColumnEntry> _known = [];

    /// <summary>Initializes a new instance of the <see cref="ColumnPicker"/> class.</summary>
    /// <param name="changed">Called after a change by the user.</param>
    private ColumnPicker(Action changed)
    {
        _changed = changed;
        _buttons = Build.Row(
            Build.Action("All", "Select every listed column", () => CheckAll(true)),
            Build.Action("None", "Clear every listed column", () => CheckAll(false)),
            Build.IconAction(Icons.Up, "Move up (Alt+Up)", () => Move(-1)),
            Build.IconAction(Icons.Down, "Move down (Alt+Down)", () => Move(1)));
    }

    /// <summary>Gets the selected columns in order.</summary>
    internal IReadOnlyList<string> Selected
    {
        get
        {
            var names = new List<string>();
            foreach (var entry in _all)
            {
                if (entry.IsChecked)
                {
                    names.Add(entry.Name);
                }
            }

            return names;
        }
    }

    /// <summary>Creates the control.</summary>
    /// <param name="name">Accessible name.</param>
    /// <param name="changed">Called after a change by the user.</param>
    /// <returns>The control.</returns>
    internal static ColumnPicker Create(string name, Action changed)
    {
        var picker = new ColumnPicker(changed);
        picker._list.Classes.Add(AppStyles.Dense);
        picker._list.ItemsSource = picker._entries;
        picker._list.ItemTemplate = new FuncDataTemplate<ColumnEntry>((entry, _) => entry is null ? new Panel() : picker.CreateRow(entry));
        picker._list.AddHandler(KeyDownEvent, picker.OnKey, RoutingStrategies.Tunnel);
        AutomationProperties.SetName(picker._list, name);
        _ = Build.Paint(picker._list, BorderBrushProperty, Palette.Border);
        AutomationProperties.SetName(picker._search, "Find a column");
        picker._search.TextChanged += (_, _) => picker.List();
        picker._search.KeyDown += (_, e) => picker.OnSearchKey(e);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([picker._search, picker._nothing, picker._list, picker._buttons]);
        picker.Content = layout;
        return picker;
    }

    /// <summary>Replaces the offered columns. Columns that are still offered keep their state, and the list keeps its row and the keyboard. Controls that have the keyboard stay visible.</summary>
    /// <param name="choices">Columns.</param>
    internal void Offer(IReadOnlyList<FormChoice> choices)
    {
        Remember();
        if (_all.Count != 0 && IsSame(_known, choices))
        {
            return;
        }

        // Replaced rows lose the keyboard at once.
        var (focused, current) = (FocusFinder.IsWithin(_list), (_list.SelectedItem as ColumnEntry)?.Name);
        _all.Clear();
        foreach (var choice in choices)
        {
            _all.Add(new(choice.Text, choice.Detail, _known.TryGetValue(choice.Text, out var entry) ? entry.IsChecked : choice.IsChecked));
        }

        ShowParts(focused);
        List(current);
        if (focused)
        {
            ReturnKeyboard();
        }
    }

    /// <summary>Reports whether columns are offered already.</summary>
    /// <param name="known">Offered columns by name.</param>
    /// <param name="choices">Columns.</param>
    /// <returns>Whether the list can stay as it is.</returns>
    private static bool IsSame(Dictionary<string, ColumnEntry> known, IReadOnlyList<FormChoice> choices)
    {
        foreach (var choice in choices)
        {
            if (!known.TryGetValue(choice.Text, out var entry) || entry.Detail != choice.Detail)
            {
                return false;
            }
        }

        return choices.Count == known.Count;
    }

    /// <summary>Remembers the marks of the offered columns.</summary>
    private void Remember()
    {
        if (_all.Count == 0)
        {
            return;
        }

        var known = new Dictionary<string, ColumnEntry>(StringComparer.Ordinal);
        foreach (var entry in _all)
        {
            known[entry.Name] = entry;
        }

        _known = known;
    }

    /// <summary>Shows the parts that suit the number of columns. A part that has the keyboard stays.</summary>
    /// <param name="needsButtons">Whether the buttons take the keyboard when there are no rows.</param>
    private void ShowParts(bool needsButtons)
    {
        _search.IsVisible = _all.Count > SearchedColumns || FocusFinder.IsWithin(_search);
        _nothing.IsVisible = _all.Count == 0;
        _buttons.IsVisible = !_nothing.IsVisible || needsButtons || FocusFinder.IsWithin(_buttons);
        _list.IsVisible = !_nothing.IsVisible;

        // The dialog keeps its size while the list becomes shorter.
        _list.MinHeight = _search.IsVisible ? ListHeight : 0;
    }

    /// <summary>Gives the keyboard back to the rows, or to the buttons when there are none.</summary>
    private void ReturnKeyboard()
    {
        if (_entries.Count == 0)
        {
            _ = FocusFinder.Focus(_buttons);
        }
        else
        {
            FocusRow(_list.SelectedIndex);
        }
    }

    /// <summary>Lists the columns that contain the search text.</summary>
    /// <param name="current">Column of the row that is selected when it is listed, or null for the first one.</param>
    private void List(string? current = null)
    {
        var text = _search.IsVisible ? _search.Text?.Trim() ?? string.Empty : string.Empty;
        _entries.Clear();
        _entries.AddRange(_all.FindAll(entry => entry.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)));
        var row = _entries.Count == 0 ? -1 : 0;
        for (var index = 1; index < _entries.Count && current is not null; index++)
        {
            row = _entries[index].Name == current ? index : row;
        }

        _list.SelectedIndex = row;
    }

    /// <summary>Moves the keyboard to a row.</summary>
    /// <param name="row">Position in the list.</param>
    private void FocusRow(int row)
    {
        _list.ScrollIntoView(row);
        UpdateLayout();
        _ = _list.ContainerFromIndex(row)?.Focus();
    }

    /// <summary>Moves from the search text into the list.</summary>
    /// <param name="e">Key details.</param>
    private void OnSearchKey(KeyEventArgs e)
    {
        if (e is not { Key: Key.Down, KeyModifiers: KeyModifiers.None })
        {
            return;
        }

        e.Handled = _list.ContainerFromIndex(_list.SelectedIndex)?.Focus(NavigationMethod.Directional) is true;
    }

    /// <summary>Creates a row.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>The row.</returns>
    private DockPanel CreateRow(ColumnEntry entry)
    {
        var check = new CheckBox { Content = entry.Name.Replace("_", "__", StringComparison.Ordinal), IsChecked = entry.IsChecked, IsTabStop = false, Focusable = false, MinHeight = 0 };
        check.IsCheckedChanged += (_, _) =>
        {
            entry.IsChecked = check.IsChecked is true;
            _changed();
        };
        check.Click += (_, _) =>
        {
            // The keys that move a column act on the row that was clicked last.
            _list.SelectedItem = entry;
            _ = _list.ContainerFromItem(entry)?.Focus();
        };
        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        var detail = Build.Label(entry.Detail, Palette.Muted);
        detail.Margin = new(0, 0, Build.Gap, 0);
        row.Children.Add(Build.Docked(detail, Dock.Right));
        row.Children.Add(check);
        return row;
    }

    /// <summary>Selects or clears every listed column.</summary>
    /// <param name="selected">New state.</param>
    private void CheckAll(bool selected)
    {
        foreach (var entry in _entries)
        {
            entry.IsChecked = selected;
        }

        Rebuild(_list.SelectedIndex, FocusFinder.IsWithin(_list));
    }

    /// <summary>Moves the current column.</summary>
    /// <param name="offset">Direction.</param>
    private void Move(int offset)
    {
        var from = _list.SelectedIndex;
        var to = from + offset;
        if (from < 0 || to < 0 || to >= _entries.Count)
        {
            return;
        }

        // Replaced rows lose the keyboard at once.
        var focused = FocusFinder.IsWithin(_list);
        Reorder(_entries[from], _entries[to]);
        (_entries[from], _entries[to]) = (_entries[to], _entries[from]);
        Rebuild(to, focused);
    }

    /// <summary>Puts a column in the place of its neighbor in the list. Columns that are not listed keep their order.</summary>
    /// <param name="moved">Column.</param>
    /// <param name="neighbor">Next or previous listed column.</param>
    private void Reorder(ColumnEntry moved, ColumnEntry neighbor)
    {
        var place = _all.IndexOf(neighbor);
        _ = _all.Remove(moved);
        _all.Insert(place, moved);
    }

    /// <summary>Shows changed rows again.</summary>
    /// <param name="selected">Current row.</param>
    /// <param name="focused">Whether the list had the keyboard before the change.</param>
    private void Rebuild(int selected, bool focused)
    {
        _list.ItemsSource = null;
        _list.ItemsSource = _entries;
        _list.SelectedIndex = selected;
        _changed();
        if (focused && selected >= 0)
        {
            FocusRow(selected);
        }
    }

    /// <summary>Selects and moves columns with the keyboard, and lets Enter submit the form.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        var alt = e.KeyModifiers == KeyModifiers.Alt;
        switch (e.Key)
        {
            case Key.Space when _list.SelectedItem is ColumnEntry entry:
            {
                entry.IsChecked = !entry.IsChecked;
                Rebuild(_list.SelectedIndex, true);
                break;
            }

            case Key.Up when alt:
            {
                Move(-1);
                break;
            }

            case Key.Down when alt:
            {
                Move(1);
                break;
            }

            case Key.Enter when e.KeyModifiers == KeyModifiers.None:
            {
                // The list would use the key up, so that the default button of the dialog never receives it.
                RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = e.Key, PhysicalKey = e.PhysicalKey, Source = this });
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }
}
