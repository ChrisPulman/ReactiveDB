// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Finds text and rows in a grid.</summary>
internal sealed class GridFindBar : UserControl, IDisposable
{
    /// <summary>Width of the text input.</summary>
    private const double TextWidth = 220;

    /// <summary>Width of the row input.</summary>
    private const double RowWidth = 90;

    /// <summary>Space around the inputs.</summary>
    private static readonly Thickness BarMargin = new(8, 5);

    /// <summary>Grid to search.</summary>
    private readonly ResultGrid _grid;

    /// <summary>Text to find.</summary>
    private readonly TextBox _text = new() { Width = TextWidth, PlaceholderText = "Find in these rows" };

    /// <summary>Row to select.</summary>
    private readonly TextBox _row = new() { Width = RowWidth, PlaceholderText = "Row" };

    /// <summary>Outcome of the search.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Stops the present search.</summary>
    private CancellationTokenSource? _searching;

    /// <summary>Initializes a new instance of the <see cref="GridFindBar"/> class.</summary>
    /// <param name="grid">Grid to search.</param>
    private GridFindBar(ResultGrid grid)
    {
        _grid = grid;
        IsVisible = false;
    }

    /// <summary>Gets the displayed outcome of the search.</summary>
    internal string Outcome => _status.Text ?? string.Empty;

    /// <inheritdoc/>
    public void Dispose()
    {
        _searching?.Cancel();
        _searching?.Dispose();
        _searching = null;
    }

    /// <summary>Creates a hidden bar.</summary>
    /// <param name="grid">Grid to search.</param>
    /// <returns>The bar.</returns>
    internal static GridFindBar Create(ResultGrid grid)
    {
        var bar = new GridFindBar(grid);
        AutomationProperties.SetName(bar._text, "Find text");
        AutomationProperties.SetName(bar._row, "Go to row");
        AutomationProperties.SetLiveSetting(bar._status, AutomationLiveSetting.Polite);
        ToolTip.SetTip(bar._text, "Enter finds the next cell, Shift+Enter the previous one");
        ToolTip.SetTip(bar._row, "Enter goes to the row");
        var layout = new WrapPanel { Margin = BarMargin, ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        layout.Children.AddRange(
        [
            bar._text,
            Build.Action("Previous", "Find the previous cell (Shift+F3)", () => bar.Find(false)),
            Build.Action("Next", "Find the next cell (F3)", () => bar.Find(true)),
            bar._row,
            Build.Action("Go", "Go to the row", bar.GoTo),
            Build.IconAction(Icons.Close, "Close find bar", bar.Close),
            bar._status,
        ]);
        bar.Content = Build.Paint(new Border { Child = layout }, Border.BackgroundProperty, Palette.Header);
        bar.VerticalAlignment = VerticalAlignment.Top;
        return bar;
    }

    /// <summary>Shows the bar and starts typing a text.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void OpenText() => Open(_text);

    /// <summary>Shows the bar and starts typing a row.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void OpenRow() => Open(_row);

    /// <summary>Finds the text again, or asks for one.</summary>
    /// <param name="forward">Whether to search towards the end.</param>
    internal void Find(bool forward)
    {
        if (string.IsNullOrEmpty(_text.Text))
        {
            OpenText();
            return;
        }

        FindAsync(_text.Text, forward).Watch();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter && _text.IsFocused)
        {
            Find((e.KeyModifiers & KeyModifiers.Shift) == 0);
            e.Handled = true;
        }
        else if (e.Key is Key.Enter && _row.IsFocused)
        {
            GoTo();
            e.Handled = true;
        }
    }

    /// <summary>Shows the bar.</summary>
    /// <param name="input">Input that receives the keyboard.</param>
    private void Open(TextBox input)
    {
        IsVisible = true;

        // An input that was never visible has no place in the window yet and would refuse the keyboard.
        UpdateLayout();
        _ = input.Focus();
        input.SelectAll();
    }

    /// <summary>Hides the bar and returns to the grid.</summary>
    private void Close()
    {
        Dispose();
        _status.Text = string.Empty;
        IsVisible = false;
        _ = _grid.Focus();
    }

    /// <summary>Searches on a worker thread. A new search replaces the present one.</summary>
    /// <param name="text">Text to find.</param>
    /// <param name="forward">Whether to search towards the end.</param>
    /// <returns>Completion of the search.</returns>
    private async Task FindAsync(string text, bool forward)
    {
        Dispose();
        var searching = new CancellationTokenSource();
        _searching = searching;
        _status.Text = "Searching…";
        try
        {
            var row = await _grid.FindAsync(text, forward, searching.Token);
            var place = row == _grid.Range.Row ? $"Row {row + 1:N0}" : $"Found in row {row + 1:N0}";
            _status.Text = row < 0 ? NotFound() : place;
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
        {
            // Another search or result replaced this one and shows its own outcome.
            if (ReferenceEquals(_searching, searching))
            {
                _status.Text = string.Empty;
            }
        }
        catch (Exception error)
        {
            _status.Text = ErrorText.For(error);
        }
    }

    /// <summary>Explains a search without a match. Rows that are not loaded were not searched in a large table.</summary>
    /// <returns>The sentence.</returns>
    private string NotFound() => _grid.Source is { } source && !GridReader.ReadsAll(source)
        ? "Not found in the loaded rows. Find in all columns searches every row."
        : "Not found";

    /// <summary>Selects the entered row.</summary>
    private void GoTo()
    {
        const NumberStyles styles = NumberStyles.AllowThousands | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!long.TryParse(_row.Text, styles, CultureInfo.CurrentCulture, out var row) || row < 1)
        {
            _status.Text = "Enter a row number, starting with 1.";
            return;
        }

        var last = _grid.Source?.Count ?? 0;
        var limit = _grid.Source is { HasMore: true } ? $"Only {last:N0} rows are known so far. Try again in a moment." : $"The last row is {last:N0}.";
        _grid.GoTo((int)Math.Min(row, last) - 1);
        _status.Text = row > last ? limit : string.Empty;
        _ = _grid.Focus();
    }
}
