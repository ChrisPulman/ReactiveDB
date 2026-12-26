// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Finds tables of a source in its diagram, including those that are not displayed.</summary>
internal sealed class DiagramSearch : UserControl
{
    /// <summary>Width of the input.</summary>
    private const double InputWidth = 190;

    /// <summary>The shown diagram.</summary>
    private readonly DiagramPane _pane;

    /// <summary>Text to find.</summary>
    private readonly TextBox _input = new() { Width = InputWidth, PlaceholderText = "Find a table" };

    /// <summary>Number of results.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Found tables, best matches first.</summary>
    private readonly List<int> _found = [];

    /// <summary>Tables that were searched. The results are positions in them.</summary>
    private ModelGraph? _graph;

    /// <summary>Position of the latest result, or -1.</summary>
    private int _current = -1;

    /// <summary>Whether the first result is shown as soon as the tables were read.</summary>
    private bool _isRequested;

    /// <summary>Initializes a new instance of the <see cref="DiagramSearch"/> class.</summary>
    /// <param name="pane">Diagram.</param>
    internal DiagramSearch(DiagramPane pane)
    {
        _pane = pane;
        AutomationProperties.SetName(_input, "Find a table");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        ToolTip.SetTip(_input, Gestures.Local("Enter shows the next table, Shift+Enter the previous one (Ctrl+F)"));
        _input.TextChanged += (_, _) =>
        {
            _isRequested = false;
            Search();
        };
        _input.KeyDown += OnInputKey;
        _status.IsVisible = false;
        Content = Build.Row(_input, _status);
    }

    /// <summary>Starts typing.</summary>
    internal void Open()
    {
        _ = _input.Focus();
        _input.SelectAll();
    }

    /// <summary>Searches again after the diagram changed, and stays at the latest result while it is still one.</summary>
    internal void Refresh()
    {
        var item = _current < 0 ? null : _graph!.Tables[_found[_current]].Item;
        Search();
        if (item is not null && _found.IndexOf(_graph!.Find(item)) is >= 0 and var position)
        {
            Describe(position);
        }

        if (!_isRequested)
        {
            return;
        }

        _isRequested = false;
        if (_found.Count != 0)
        {
            Go(1);
        }
    }

    /// <summary>Finds the tables that match the text.</summary>
    private void Search()
    {
        _found.Clear();
        _current = -1;
        var text = _input.Text?.Trim() ?? string.Empty;
        _graph = _pane.Graph;
        if (_graph is not { } graph || text.Length == 0)
        {
            Publish(0);
            return;
        }

        var prefix = 0;
        for (var index = 0; index < graph.Tables.Count; index++)
        {
            var position = graph.Tables[index].Item.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase);
            if (position == 0)
            {
                _found.Insert(prefix, index);
                prefix++;
            }
            else if (position > 0)
            {
                _found.Add(index);
            }
        }

        Publish(text.Length);
    }

    /// <summary>Shows the outcome.</summary>
    /// <param name="length">Length of the text.</param>
    private void Publish(int length)
    {
        var shown = new HashSet<int>();
        foreach (var table in _found)
        {
            if (_pane.Canvas.Scene?.Find(table) is not null)
            {
                _ = shown.Add(table);
            }
        }

        _pane.Canvas.Found = shown;
        _status.IsVisible = length != 0;
        var hidden = _found.Count - shown.Count;
        _status.Text = (_found.Count, hidden) switch
        {
            (0, _) => "No table found",
            (var count, 0) => $"{count.ToString("N0", CultureInfo.CurrentCulture)} found",
            (var count, _) => $"{count.ToString("N0", CultureInfo.CurrentCulture)} found, {hidden.ToString("N0", CultureInfo.CurrentCulture)} not shown",
        };
    }

    /// <summary>Names a result.</summary>
    /// <param name="position">Its position in the results.</param>
    private void Describe(int position)
    {
        _current = position;
        _status.Text = $"{_graph!.Tables[_found[position]].Item.Name}, {(position + 1).ToString("N0", CultureInfo.CurrentCulture)} of {StatusText.Count(_found.Count, "table")}";
    }

    /// <summary>Shows another result.</summary>
    /// <param name="step">Distance from the latest one.</param>
    private void Go(int step)
    {
        Describe(_current < 0 ? 0 : (_current + step) % _found.Count);
        _pane.Reveal(_graph!.Tables[_found[_current]].Item);
    }

    /// <summary>Shows the next result or leaves the search.</summary>
    /// <param name="sender">Input.</param>
    /// <param name="e">Key details.</param>
    private void OnInputKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter when _found.Count != 0:
            {
                Go((e.KeyModifiers & KeyModifiers.Shift) == 0 ? 1 : _found.Count - 1);
                break;
            }

            case Key.Enter when _graph is null && !string.IsNullOrWhiteSpace(_input.Text):
            {
                _isRequested = true;
                break;
            }

            case Key.Escape:
            {
                _input.Text = string.Empty;
                _ = _pane.Canvas.Focus();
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
