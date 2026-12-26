// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Shell;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Links;

/// <summary>A list with its actions: a line of buttons, a grid, and a hint while the list is empty.</summary>
internal sealed class LinkTable : UserControl, IDisposable
{
    /// <summary>Largest width of the hint.</summary>
    private const double HintWidth = 420;

    /// <summary>Space around the buttons and the hint.</summary>
    private const double Margins = 8;

    /// <summary>Rows of the grid.</summary>
    private readonly RowList _rows;

    /// <summary>Grid with its scroll bars.</summary>
    private readonly GridPanel _panel;

    /// <summary>Actions with their buttons.</summary>
    private readonly List<(LinkAction Action, Button Button)> _actions = [];

    /// <summary>Length of the longest text that each column has shown.</summary>
    private readonly int[] _lengths;

    /// <summary>Text shown while there are no rows.</summary>
    private readonly TextBlock _hint = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Line of buttons.</summary>
    private readonly WrapPanel _buttons = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap, Margin = new(Margins, Margins, Margins, Margins) };

    /// <summary>Subscriptions to the grid.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Initializes a new instance of the <see cref="LinkTable"/> class.</summary>
    /// <param name="columns">Column names.</param>
    /// <param name="report">Receives copy results.</param>
    private LinkTable(string[] columns, Action<string> report)
    {
        _rows = new(columns);
        _lengths = new int[columns.Length];
        _panel = GridPanel.Create(report);
    }

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid => _panel.Grid;

    /// <summary>Gets the number of rows.</summary>
    internal int Count => _rows.Count;

    /// <summary>Gets the selected row, or -1 when there is none.</summary>
    internal int Selected => Grid.Current is { Row: var row } && row < _rows.Count ? row : -1;

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        _panel.Dispose();
        _rows.Dispose();
    }

    /// <summary>Creates a list.</summary>
    /// <param name="name">Accessible name.</param>
    /// <param name="hint">Text shown while there are no rows, which says what to do.</param>
    /// <param name="columns">Column names.</param>
    /// <param name="report">Receives copy results.</param>
    /// <param name="actions">Actions in display order.</param>
    /// <returns>The list.</returns>
    internal static LinkTable Create(string name, string hint, string[] columns, Action<string> report, params ReadOnlySpan<LinkAction> actions)
    {
        var table = new LinkTable(columns, report);
        foreach (var action in actions)
        {
            var button = Build.Action(action.Text, action.Tip, () => table.Run(action));
            table._actions.Add((action, button));
            table._buttons.Children.Add(button);
        }

        AutomationProperties.SetName(table.Grid, name);
        table._hint.Text = hint;
        table._hint.MaxWidth = HintWidth;
        table._hint.TextAlignment = TextAlignment.Center;
        table._hint.Margin = new(Margins);
        table._hint.HorizontalAlignment = HorizontalAlignment.Center;
        table._hint.VerticalAlignment = VerticalAlignment.Center;
        table._hint.IsHitTestVisible = false;
        table._panel.Commands = table.Menu;
        table.Grid.Moments.Writer = static (_, value) => CellNumber.Grouped(value);
        table.Grid.Show(table._rows);
        table.Grid.KeyDown += table.OnKey;
        _ = table.Grid.Selected.Subscribe(_ => table.UpdateActions()).DisposeWith(table._subscriptions);
        _ = table.Grid.Opened.Subscribe(_ => table.RunDefault()).DisposeWith(table._subscriptions);

        var layout = new Grid { RowDefinitions = new("Auto,*") };
        layout.Children.Add(table._buttons);
        layout.Children.Add(Build.Placed(table._panel, 1, 0));
        layout.Children.Add(Build.Placed(table._hint, 1, 0));
        table.Content = layout;
        table.UpdateActions();
        return table;
    }

    /// <summary>Replaces the rows. The selection stays, and the column widths too unless a longer text arrives.</summary>
    /// <param name="rows">Rows in column order.</param>
    /// <param name="selectsNew">Whether one more row at the end is selected, so that the next action applies to what was just added.</param>
    /// <param name="added">Number of new rows before the selected one, which the selection follows.</param>
    internal void Show(object?[][] rows, bool selectsNew = false, int added = 0)
    {
        var previous = _rows.Count;
        _rows.Replace(rows);
        Grid.Shift(added);
        if (previous == 0 && rows.Length > 0)
        {
            Grid.Show(_rows);
        }

        // The grid follows a changed source later, and it cannot measure rows that it does not know. Without a size it measures when it appears.
        Grid.Update();
        FitLonger(rows, previous > 0 && Grid.Viewport.Height > 0);
        if (selectsNew && previous > 0 && rows.Length == previous + 1)
        {
            Grid.Select(previous, 0);
        }

        _hint.IsVisible = rows.Length == 0;
        UpdateActions();
    }

    /// <summary>Moves the keyboard to the rows, or to the first button that can be used while there are none.</summary>
    internal void FocusRows()
    {
        // A list that was just made visible joins the visual tree during layout, and only then can it take the keyboard.
        UpdateLayout();
        if (_rows.Count > 0 || !FocusFinder.Focus(_buttons))
        {
            _ = Grid.Focus();
        }
    }

    /// <summary>Enables the actions that apply to the selected row. When the button with the keyboard cannot be used any more, the rows receive the keyboard.</summary>
    internal void UpdateActions()
    {
        var row = Selected;
        var used = FocusFinder.IsWithin(_buttons) ? FocusFinder.Current(_buttons) : null;
        foreach (var (action, button) in _actions)
        {
            button.IsEnabled = action.IsReady(row);
            button.Content = row >= 0 && action.TextFor is { } text ? text(row) : action.Text;
        }

        if (used is { IsEffectivelyEnabled: false })
        {
            _ = Grid.Focus();
        }
    }

    /// <summary>Widens the columns that received a longer text than before.</summary>
    /// <param name="rows">New rows.</param>
    /// <param name="isShown">Whether the grid is on the screen and has measured these columns before.</param>
    private void FitLonger(object?[][] rows, bool isShown)
    {
        for (var column = 0; column < _lengths.Length; column++)
        {
            var longest = 0;
            foreach (var row in rows)
            {
                longest = Math.Max(longest, row[column] is string text ? text.Length : 0);
            }

            if (longest <= _lengths[column])
            {
                continue;
            }

            _lengths[column] = longest;
            if (isShown)
            {
                Grid.FitColumn(column);
            }
        }
    }

    /// <summary>Creates the commands of the context menu.</summary>
    /// <param name="target">Place of the menu.</param>
    /// <returns>The menu entries.</returns>
    private List<MenuItem> Menu(GridTarget target)
    {
        var row = Selected;
        return _actions.ConvertAll(entry => Build.Command(
            row >= 0 && entry.Action.TextFor is { } text ? text(row) : entry.Action.Text,
            () => Run(entry.Action),
            entry.Action.IsReady(row)));
    }

    /// <summary>Runs an action for the selected row if it applies.</summary>
    /// <param name="action">Action.</param>
    private void Run(LinkAction action)
    {
        if (action.IsReady(Selected))
        {
            action.Run(Selected);
        }
    }

    /// <summary>Runs the action of Enter and a double-click.</summary>
    private void RunDefault()
    {
        if (_actions.Find(static entry => entry.Action.IsDefault).Action is { } action)
        {
            Run(action);
        }
    }

    /// <summary>Runs the action of the Delete key.</summary>
    /// <param name="sender">Grid.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || !Gestures.IsDelete(e.Key) || e.KeyModifiers != KeyModifiers.None || _actions.Find(static entry => entry.Action.IsRemoval).Action is not { } action)
        {
            return;
        }

        e.Handled = true;
        Run(action);
    }
}
