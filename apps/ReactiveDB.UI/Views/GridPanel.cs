// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>A grid with scroll bars, a find bar, a context menu and copying.</summary>
internal sealed class GridPanel : UserControl, IDisposable
{
    /// <summary>Time without a change before a selection is summarized.</summary>
    private static readonly TimeSpan SummaryDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>Time before a calculation is announced.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(300);

    /// <summary>Vertical scroll bar.</summary>
    private readonly ScrollBar _vertical = new() { Orientation = Orientation.Vertical, AllowAutoHide = false };

    /// <summary>Horizontal scroll bar.</summary>
    private readonly ScrollBar _horizontal = new() { Orientation = Orientation.Horizontal, AllowAutoHide = false };

    /// <summary>Subscriptions to the grid.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Receives short outcomes, such as the number of copied values.</summary>
    private readonly Action<string> _report;

    /// <summary>Finds text and rows.</summary>
    private readonly GridFindBar _find;

    /// <summary>Stops work when the panel is closed.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Stops the present copy.</summary>
    private CancellationTokenSource? _copying;

    /// <summary>Stops the present summary.</summary>
    private CancellationTokenSource? _summarizing;

    /// <summary>Whether scroll bar values are being copied from the grid.</summary>
    private bool _synchronizing;

    /// <summary>Initializes a new instance of the <see cref="GridPanel"/> class.</summary>
    /// <param name="report">Receives short outcomes.</param>
    private GridPanel(Action<string> report)
    {
        _report = report;
        _find = GridFindBar.Create(Grid);
    }

    /// <summary>Gets the grid.</summary>
    internal ResultGrid Grid { get; } = ResultGrid.Create();

    /// <summary>Gets a label with the statistics of the selection. The owner decides where it is shown.</summary>
    internal TextBlock Summary { get; } = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Gets or sets the function that adds commands to the start of the context menu.</summary>
    internal Func<GridTarget, IReadOnlyList<Control>>? Commands { get; set; }

    /// <summary>Gets or sets a value indicating whether the menu of a cell opens its value. An owner with a command of its own for that turns it off.</summary>
    internal bool OffersValue { get; set; } = true;

    /// <summary>Gets or sets the function that completes a copy, for example with a table name and dialect. It returns null, and says why, when nothing can be copied now.</summary>
    internal Func<CopyRequest, CopyRequest?>? Prepare { get; set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing.Cancel();
        _copying?.Dispose();
        _copying = null;
        _summarizing?.Dispose();
        _summarizing = null;
        _subscriptions.Dispose();
        _find.Dispose();
        Grid.Dispose();
        _closing.Dispose();
    }

    /// <summary>Creates a panel.</summary>
    /// <param name="report">Receives short outcomes.</param>
    /// <returns>The panel.</returns>
    internal static GridPanel Create(Action<string> report)
    {
        const int gridRow = 1;
        const int barRow = 2;
        var panel = new GridPanel(report);
        var layout = new Grid { RowDefinitions = new("Auto,*,Auto"), ColumnDefinitions = new("*,Auto") };
        Avalonia.Controls.Grid.SetColumnSpan(panel._find, 1 + 1);
        layout.Children.Add(panel._find);
        layout.Children.Add(Build.Placed(panel.Grid, gridRow, 0));
        layout.Children.Add(Build.Placed(panel._vertical, gridRow, 1));
        layout.Children.Add(Build.Placed(panel._horizontal, barRow, 0));
        panel.Content = layout;
        panel._vertical.ValueChanged += (_, _) => panel.MoveGrid();
        panel._horizontal.ValueChanged += (_, _) => panel.MoveGrid();
        panel.Grid.Menu = panel.CreateMenu;
        _ = panel.Grid.Scrolled.Subscribe(_ => panel.MoveBars()).DisposeWith(panel._subscriptions);
        _ = panel.Grid.Copying.Subscribe(style => _ = panel.CopyAsync(style)).DisposeWith(panel._subscriptions);
        _ = panel.Grid.Refused.Subscribe(report).DisposeWith(panel._subscriptions);
        _ = panel.Grid.Selected.Throttle(SummaryDelay).ObserveOn(AvaloniaScheduler.For(Dispatcher.UIThread)).Subscribe(_ => panel.Summarize()).DisposeWith(panel._subscriptions);
        AutomationProperties.SetLiveSetting(panel.Summary, AutomationLiveSetting.Polite);
        return panel;
    }

    /// <summary>Opens the find bar to type a text.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowFind() => _find.OpenText();

    /// <summary>Opens the find bar to type a row number.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ShowGoTo() => _find.OpenRow();

    /// <summary>Copies the selection without blocking the interface. A copy that is still running is given up, because it would replace this one.</summary>
    /// <param name="style">Text format.</param>
    /// <returns>Completion of the copy.</returns>
    internal async Task CopyAsync(CopyStyle style)
    {
        if (Grid.CreateCopy(style) is not { } request || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        if (request.Cells > GridCopy.MaximumCells)
        {
            _report($"The selection has {request.Cells:N0} cells. Copy up to {GridCopy.MaximumCells:N0}, or export the result.");
            return;
        }

        var token = StartCopy();
        try
        {
            if ((Prepare is { } prepare ? prepare(request) : request) is not { } complete)
            {
                return;
            }

            var text = await Task.Run(() => GridCopy.FormatAsync(complete, token), token);
            token.ThrowIfCancellationRequested();
            await clipboard.SetTextAsync(text);
            _report($"Copied {StatusText.Count(request.Cells, "value")}.");
        }
        catch (Exception error) when (!token.IsCancellationRequested)
        {
            _report(ErrorText.For(error));
        }
        catch (OperationCanceledException)
        {
            // The panel was closed or something else was copied, so nobody waits for the text.
            return;
        }
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        // Pages use the same keys together with Shift.
        var command = e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta;
        if (e.Key is Key.F3)
        {
            _find.Find((e.KeyModifiers & KeyModifiers.Shift) == 0);
        }
        else if (command && e.Key is Key.F)
        {
            ShowFind();
        }
        else if (command && e.Key is Key.G)
        {
            ShowGoTo();
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    /// <summary>Creates a command with its shortcut.</summary>
    /// <param name="text">Name.</param>
    /// <param name="gesture">Shortcut.</param>
    /// <param name="click">Action.</param>
    /// <returns>The menu item.</returns>
    private static MenuItem Command(string text, KeyGesture gesture, Action click)
    {
        var item = Build.Command(text, click);
        item.InputGesture = gesture;
        return item;
    }

    /// <summary>Creates the context menu of a place.</summary>
    /// <param name="target">Place.</param>
    /// <returns>Menu items.</returns>
    private List<Control> CreateMenu(GridTarget target)
    {
        var items = new List<Control>();
        if (Commands?.Invoke(target) is { Count: > 0 } commands)
        {
            items.AddRange(commands);
            items.Add(new Separator());
        }

        if (target.Kind is GridTargetKind.Header)
        {
            AddHeaderCommands(items, target.Column);
            return items;
        }

        if (target.Kind is GridTargetKind.Cell && !Grid.IsEditable && OffersValue)
        {
            // The selection follows its rows while the menu is open, and the pointed cell belongs to it.
            var distance = target.Row - Grid.Range.Row;
            items.Add(Command("View value", new(Key.Enter), () => ShowValue(target with { Row = Grid.Range.Row + distance })));
        }

        var other = new MenuItem { Header = "Copy as" };
        _ = other.Items.Add(Build.Command("INSERT statements", () => _ = CopyAsync(CopyStyle.Insert)));
        _ = other.Items.Add(Build.Command("JSON", () => _ = CopyAsync(CopyStyle.Json)));
        _ = other.Items.Add(Build.Command("Markdown table", () => _ = CopyAsync(CopyStyle.Markdown)));
        items.AddRange(
        [
            Command("Copy", new(Key.C, KeyModifiers.Control), () => _ = CopyAsync(CopyStyle.Plain)),
            Command("Copy with column names", new(Key.C, KeyModifiers.Control | KeyModifiers.Shift), () => _ = CopyAsync(CopyStyle.Headers)),
            other,
            new Separator(),
            Command("Find…", new(Key.F, KeyModifiers.Control), ShowFind),
            Command("Go to row…", new(Key.G, KeyModifiers.Control), ShowGoTo),
        ]);
        if (target.Kind is GridTargetKind.Cell)
        {
            // The keyboard cannot reach the column names, so their menu is also offered here.
            var column = new MenuItem { Header = "Column" };
            foreach (var item in CreateMenu(target with { Kind = GridTargetKind.Header }))
            {
                _ = column.Items.Add(item);
            }

            items.Add(column);
        }

        return items;
    }

    /// <summary>Adds the commands of a column name.</summary>
    /// <param name="items">Menu items.</param>
    /// <param name="column">Column of the result.</param>
    private void AddHeaderCommands(List<Control> items, int column)
    {
        var columns = Grid.Columns;
        var name = Grid.Source?.Columns.Current is { } names && column < names.Length ? names[column] : string.Empty;
        items.AddRange(
        [
            Build.Command("Copy name", () => TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(name)?.Watch()),
            Build.Command("Fit to contents", () => Grid.FitColumn(column)),
            new Separator(),
            Build.Command("Hide column", () => Grid.HideColumn(column), columns.Count > 1),
            Build.Command("Show all columns", Grid.ShowColumns, columns.Count < columns.All),
            Build.Command("Freeze up to this column", () => Grid.FreezeColumns(column)),
            Build.Command("Unfreeze columns", () => Grid.FreezeColumns(-1), columns.Frozen != 0),
        ]);
    }

    /// <summary>Shows the complete value of a cell.</summary>
    /// <param name="target">Cell.</param>
    private void ShowValue(in GridTarget target)
    {
        // Of several selected rows, the pointed one can be gone while others stay.
        if (Grid.IsReleased || target.Row < Grid.Range.Top || target.Row > Grid.Range.Bottom)
        {
            _report(ResultGrid.NothingSelected);
            return;
        }

        if (Grid.Source is not { } source || target.Row >= source.Count)
        {
            return;
        }

        if (source.Row(target.Row) is not { } values)
        {
            _report(EditBuffer.Loading);
            return;
        }

        Grid.Opened.OnNext((source.Columns.Current[target.Column], target.Column < values.Length ? values[target.Column] : null));
    }

    /// <summary>Gives up the present copy for a new one.</summary>
    /// <returns>Stops the new copy.</returns>
    private CancellationToken StartCopy()
    {
        _copying?.Cancel();
        _copying?.Dispose();
        _copying = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        return _copying.Token;
    }

    /// <summary>Calculates the statistics of a selection of several cells. A new selection replaces the present calculation.</summary>
    private void Summarize()
    {
        _summarizing?.Cancel();
        _summarizing?.Dispose();
        _summarizing = null;
        if (_closing.IsCancellationRequested)
        {
            return;
        }

        var range = Grid.Range;
        if (Grid.IsReleased || (range.Top == range.Bottom && range.Left == range.Right))
        {
            Summary.Text = string.Empty;
            return;
        }

        _summarizing = new();
        _ = SummarizeAsync(_summarizing.Token);
    }

    /// <summary>Calculates statistics on a worker and shows them.</summary>
    /// <param name="cancellationToken">Stops the calculation.</param>
    /// <returns>Completion of the update.</returns>
    private async Task SummarizeAsync(CancellationToken cancellationToken)
    {
        string? text = null;
        try
        {
            var reading = Grid.SummarizeAsync(cancellationToken);
            if (await Task.WhenAny(reading, Task.Delay(Patience, cancellationToken)) != reading && !cancellationToken.IsCancellationRequested)
            {
                // The statistics of the earlier selection would be taken for those of this one.
                Summary.Text = "Calculating…";
            }

            text = (await reading)?.Text;
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException or IOException)
        {
            // Another selection or result replaced this one. A row that cannot be read is reported by the grid itself.
            text = string.Empty;
        }
        catch (Exception)
        {
            text = "The selected values could not be read.";
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            Summary.Text = text ?? string.Empty;
        }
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
        Arrange(_vertical, Grid.Extent.Height, Grid.Viewport.Height, Grid.Offset.Y, Grid.RowHeight);
        Arrange(_horizontal, Grid.Extent.Width, Grid.Viewport.Width, Grid.Offset.X, Grid.RowHeight);
        _synchronizing = false;

        static void Arrange(ScrollBar bar, double extent, double viewport, double value, double step)
        {
            bar.Maximum = Math.Max(0, extent - viewport);
            bar.ViewportSize = viewport;
            bar.LargeChange = viewport;
            bar.SmallChange = step;
            bar.Value = value;
            bar.IsVisible = extent > viewport;
        }
    }
}
