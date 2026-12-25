// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>A result grid with scroll bars and a message for results without rows.</summary>
internal sealed class ResultView : UserControl, IDisposable
{
    /// <summary>Largest selection copied at once.</summary>
    private const long MaximumCells = 1_000_000;

    /// <summary>Text shown before the first query.</summary>
    private const string Introduction = "Results appear here.";

    /// <summary>Vertical scroll bar.</summary>
    private readonly ScrollBar _vertical = new() { Orientation = Orientation.Vertical, AllowAutoHide = false, SmallChange = ResultGrid.RowHeight };

    /// <summary>Horizontal scroll bar.</summary>
    private readonly ScrollBar _horizontal = new() { Orientation = Orientation.Horizontal, AllowAutoHide = false, SmallChange = ResultGrid.RowHeight };

    /// <summary>Message drawn over an empty grid.</summary>
    private readonly SelectableTextBlock _message = new() { Text = Introduction, TextWrapping = TextWrapping.Wrap, Margin = new(16) };

    /// <summary>Subscriptions to the grid.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Displayed rows.</summary>
    private ResultBuffer? _buffer;

    /// <summary>Whether scroll bar values are being copied from the grid.</summary>
    private bool _synchronizing;

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid { get; } = ResultGrid.Create();

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        Grid.Dispose();
    }

    /// <summary>Creates the view.</summary>
    /// <param name="report">Receives copy results.</param>
    /// <returns>The view.</returns>
    internal static ResultView Create(Action<string> report)
    {
        var view = new ResultView();
        _ = Build.Paint(view._message, TextBlock.ForegroundProperty, Palette.Muted);
        var layout = new Grid { RowDefinitions = new("*,Auto"), ColumnDefinitions = new("*,Auto") };
        layout.Children.Add(Build.Placed(view.Grid, 0, 0));
        layout.Children.Add(Build.Placed(view._message, 0, 0));
        layout.Children.Add(Build.Placed(view._vertical, 0, 1));
        layout.Children.Add(Build.Placed(view._horizontal, 1, 0));
        view.Content = layout;
        view._vertical.ValueChanged += (_, _) => view.MoveGrid();
        view._horizontal.ValueChanged += (_, _) => view.MoveGrid();
        _ = view.Grid.Scrolled.Subscribe(_ => view.MoveBars()).DisposeWith(view._subscriptions);
        _ = view.Grid.Copying.Subscribe(request => _ = view.CopyAsync(request.Range, request.Headers, report)).DisposeWith(view._subscriptions);
        return view;
    }

    /// <summary>Formats a selection for spreadsheets and editors.</summary>
    /// <param name="buffer">Rows.</param>
    /// <param name="range">Selection.</param>
    /// <param name="headers">Whether to include column names.</param>
    /// <returns>Tab-separated text.</returns>
    internal static string Format(ResultBuffer buffer, GridRange range, bool headers)
    {
        var text = new StringBuilder();
        if (headers)
        {
            _ = text.AppendJoin('\t', buffer.Columns.Current[range.Left..(range.Right + 1)]).AppendLine();
        }

        for (var row = range.Top; row <= range.Bottom; row++)
        {
            for (var column = range.Left; column <= range.Right; column++)
            {
                _ = text.Append(column == range.Left ? string.Empty : "\t").Append(CellText.Format(buffer.Cell(row, column)));
            }

            if (row != range.Bottom)
            {
                _ = text.AppendLine();
            }
        }

        return text.ToString();
    }

    /// <summary>Shows a message instead of rows.</summary>
    /// <param name="text">Message.</param>
    /// <param name="error">Whether the message describes a failure.</param>
    internal void ShowMessage(string text, bool error)
    {
        Show(null);
        _message.Text = text;
        _ = Build.Paint(_message, TextBlock.ForegroundProperty, error ? Palette.Danger : Palette.Muted);
        _message.IsVisible = true;
    }

    /// <summary>Shows rows, including those received later.</summary>
    /// <param name="buffer">Rows, or null to clear the grid.</param>
    internal void Show(ResultBuffer? buffer)
    {
        _buffer = buffer;
        _message.IsVisible = false;
        Grid.Show(buffer);
    }

    /// <summary>Copies a selection without blocking the interface.</summary>
    /// <param name="range">Selection.</param>
    /// <param name="headers">Whether to include column names.</param>
    /// <param name="report">Receives the outcome.</param>
    /// <returns>Completion of the copy.</returns>
    private async Task CopyAsync(GridRange range, bool headers, Action<string> report)
    {
        if (_buffer is not { Count: > 0 } buffer || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        var cells = (range.Bottom - range.Top + 1L) * (range.Right - range.Left + 1L);
        if (cells > MaximumCells)
        {
            report($"The selection has {cells:N0} cells. Copy up to {MaximumCells:N0}, or export the result.");
            return;
        }

        var text = await Task.Run(() => Format(buffer, range, headers));
        await clipboard.SetTextAsync(text);
        report(cells == 1 ? "Copied 1 value." : $"Copied {cells:N0} values.");
    }

    /// <summary>Moves the grid to the scroll bar positions.</summary>
    private void MoveGrid()
    {
        if (!_synchronizing)
        {
            Grid.Offset = new(_horizontal.Value, _vertical.Value);
        }
    }

    /// <summary>Moves the scroll bars to the grid position.</summary>
    private void MoveBars()
    {
        _synchronizing = true;
        Arrange(_vertical, Grid.Extent.Height, Grid.Viewport.Height, Grid.Offset.Y);
        Arrange(_horizontal, Grid.Extent.Width, Grid.Viewport.Width, Grid.Offset.X);
        _synchronizing = false;

        static void Arrange(ScrollBar bar, double extent, double viewport, double value)
        {
            bar.Maximum = Math.Max(0, extent - viewport);
            bar.ViewportSize = viewport;
            bar.LargeChange = viewport;
            bar.Value = value;
            bar.IsVisible = extent > viewport;
        }
    }
}
