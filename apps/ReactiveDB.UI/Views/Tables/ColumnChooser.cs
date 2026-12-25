// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Finds, shows, hides, orders and freezes the columns of a table. The list is virtualized, so wide tables stay fast.</summary>
internal sealed class ColumnChooser : UserControl
{
    /// <summary>Height of the list.</summary>
    private const double ListHeight = 250;

    /// <summary>Every column in display order.</summary>
    private readonly List<ColumnState> _columns;

    /// <summary>Columns that match the search.</summary>
    private readonly AvaloniaList<ColumnState> _matches = [];

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { Height = ListHeight, BorderThickness = new(1) };

    /// <summary>Search text.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Find a column" };

    /// <summary>Number of visible columns and the frozen one.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Whether check boxes are being changed by this view.</summary>
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="ColumnChooser"/> class.</summary>
    /// <param name="columns">Every column in display order.</param>
    /// <param name="frozen">Position in the table of the last column that stays at the left, or -1.</param>
    private ColumnChooser(IEnumerable<ColumnState> columns, int frozen)
    {
        _columns = [.. columns];
        Frozen = frozen;
    }

    /// <summary>Gets the position in the table of the last column that stays at the left, or -1.</summary>
    internal int Frozen { get; private set; }

    /// <summary>Gets every column in the chosen order.</summary>
    internal IReadOnlyList<ColumnState> Columns => _columns;

    /// <summary>Gets a value indicating whether any column is visible.</summary>
    internal bool HasShown => _columns.Exists(static column => column.IsShown);

    /// <summary>Creates the view.</summary>
    /// <param name="columns">Every column in display order.</param>
    /// <param name="frozen">Position in the table of the last column that stays at the left, or -1.</param>
    /// <returns>The view.</returns>
    internal static ColumnChooser Create(IEnumerable<ColumnState> columns, int frozen)
    {
        var chooser = new ColumnChooser(columns, frozen);
        chooser._list.Classes.Add(AppStyles.Dense);
        chooser._list.ItemsSource = chooser._matches;
        chooser._list.ItemTemplate = new FuncDataTemplate<ColumnState>((column, _) => column is null ? new Panel() : chooser.CreateRow(column));
        chooser._list.AddHandler(KeyDownEvent, chooser.OnKey, RoutingStrategies.Tunnel);
        chooser._search.TextChanged += (_, _) => chooser.Search();
        chooser._search.KeyDown += (_, e) => chooser.OnSearchKey(e);
        AutomationProperties.SetName(chooser._search, "Find a column");
        AutomationProperties.SetName(chooser._list, "Columns");
        AutomationProperties.SetLiveSetting(chooser._summary, AutomationLiveSetting.Polite);
        _ = Build.Paint(chooser._list, BorderBrushProperty, Palette.Border);
        _ = Build.Paint(chooser._list, BackgroundProperty, Palette.Surface);
        var buttons = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        buttons.Children.AddRange(
        [
            Build.Action("Show listed", "Show every column in the list", () => chooser.ShowListed(true)),
            Build.Action("Hide listed", "Hide every column in the list", () => chooser.ShowListed(false)),
            Build.Action("First", "Move the column to the start (Alt+Home)", () => chooser.Move(int.MinValue)),
            Build.IconAction(Icons.Up, "Move the column up (Alt+Up)", () => chooser.Move(-1)),
            Build.IconAction(Icons.Down, "Move the column down (Alt+Down)", () => chooser.Move(1)),
            Build.Action("Freeze", "Keep the columns up to this one at the left, or let all of them scroll again", chooser.Freeze),
            Build.Action("Reset", "Show every column in the order of the table", chooser.Reset),
        ]);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([chooser._search, buttons, chooser._list, chooser._summary]);
        chooser.Content = layout;
        chooser.Search();
        return chooser;
    }

    /// <summary>Creates a row.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The row.</returns>
    private DockPanel CreateRow(ColumnState column)
    {
        var check = new CheckBox { Content = Build.Label(column.Name), IsChecked = column.IsShown, IsTabStop = false, Focusable = false, MinHeight = 0 };
        AutomationProperties.SetName(check, column.Name);
        check.IsCheckedChanged += (_, _) =>
        {
            if (!_isUpdating)
            {
                column.IsShown = check.IsChecked is true;
                Summarize();
            }
        };
        check.Click += (_, _) =>
        {
            // The keys that move a column act on the row that was clicked last.
            _list.SelectedItem = column;
            _ = _list.ContainerFromItem(column)?.Focus();
        };
        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        row.Children.Add(Build.Docked(Build.Label(column.Index == Frozen ? $"{column.Type}, frozen up to here" : column.Type, Palette.Muted), Dock.Right));
        row.Children.Add(check);
        return row;
    }

    /// <summary>Lists the columns whose name contains the search text.</summary>
    private void Search()
    {
        var text = _search.Text?.Trim() ?? string.Empty;
        var selected = _list.SelectedItem;
        _matches.Clear();
        _matches.AddRange(_columns.FindAll(column => column.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)));
        _list.SelectedIndex = Math.Max(_matches.Count == 0 ? -1 : 0, selected is ColumnState column ? _matches.IndexOf(column) : -1);
        Summarize();
    }

    /// <summary>Moves the keyboard from the search text into the list.</summary>
    /// <param name="e">Key details.</param>
    private void OnSearchKey(KeyEventArgs e)
    {
        if (e.Key is not Key.Down || _matches.Count == 0)
        {
            return;
        }

        FocusRow(Math.Max(0, _list.SelectedIndex));
        e.Handled = true;
    }

    /// <summary>Shows or hides the listed columns.</summary>
    /// <param name="isShown">New state.</param>
    private void ShowListed(bool isShown)
    {
        foreach (var column in _matches)
        {
            column.IsShown = isShown;
        }

        Rebuild(false);
    }

    /// <summary>Moves the current column among the listed ones.</summary>
    /// <param name="offset">Number of places, limited to the ends of the list.</param>
    private void Move(int offset)
    {
        var from = _list.SelectedIndex;
        var to = offset == int.MinValue ? 0 : from + offset;
        if (from < 0 || to < 0 || to >= _matches.Count || from == to)
        {
            return;
        }

        // Neighbors in a filtered list can be far apart in the complete order.
        var focused = FocusFinder.IsWithin(_list);
        var column = _matches[from];
        var target = _matches[to];
        _ = _columns.Remove(column);
        _columns.Insert(_columns.IndexOf(target) + (to > from ? 1 : 0), column);
        _matches.Move(from, to);
        _list.SelectedIndex = to;
        Rebuild(focused);
    }

    /// <summary>Keeps the columns up to the current one at the left, or lets all of them scroll again.</summary>
    private void Freeze()
    {
        if (_list.SelectedItem is not ColumnState column)
        {
            return;
        }

        Frozen = column.Index == Frozen ? -1 : column.Index;
        Rebuild(FocusFinder.IsWithin(_list));
    }

    /// <summary>Returns to the order of the table.</summary>
    private void Reset()
    {
        _columns.Sort(static (left, right) => left.Index.CompareTo(right.Index));
        _columns.ForEach(static column => column.IsShown = true);
        Frozen = -1;
        _search.Text = string.Empty;
        Search();
        Rebuild(false);
    }

    /// <summary>Shows changed rows again.</summary>
    /// <param name="focused">Whether the keyboard returns to the current row.</param>
    private void Rebuild(bool focused)
    {
        var selected = _list.SelectedIndex;
        _isUpdating = true;
        _list.ItemsSource = null;
        _list.ItemsSource = _matches;
        _list.SelectedIndex = selected;
        _isUpdating = false;
        Summarize();
        if (focused && selected >= 0)
        {
            FocusRow(selected);
        }
    }

    /// <summary>Moves the keyboard to a row.</summary>
    /// <param name="index">Row.</param>
    private void FocusRow(int index)
    {
        _list.SelectedIndex = index;
        _list.ScrollIntoView(index);
        UpdateLayout();
        _ = _list.ContainerFromIndex(index)?.Focus(NavigationMethod.Tab);
    }

    /// <summary>Counts the visible columns, or tells that the search finds none.</summary>
    private void Summarize()
    {
        if (_matches.Count == 0)
        {
            _summary.Text = "No column name contains this text.";
            return;
        }

        var shown = 0;
        foreach (var column in _columns)
        {
            shown += column.IsShown ? 1 : 0;
        }

        var frozen = _columns.Find(column => column.Index == Frozen);
        _summary.Text = $"{shown:N0} of {StatusText.Count(_columns.Count, "column")} shown{(frozen is null ? string.Empty : $", frozen up to {frozen.Name}")}. Space shows or hides a column.";
    }

    /// <summary>Changes the current column with the keyboard.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        var alt = e.KeyModifiers == KeyModifiers.Alt;
        switch (e.Key)
        {
            case Key.Space when _list.SelectedItem is ColumnState column:
            {
                column.IsShown = !column.IsShown;
                Rebuild(true);
                break;
            }

            case Key.Enter:
            {
                // The list would use this key to select, but it belongs to the button of the dialog.
                RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Source = this, Key = e.Key });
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

            case Key.Home when alt:
            {
                Move(int.MinValue);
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
