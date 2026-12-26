// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Shell;

/// <summary>Places the explorer beside the pages, or above them in a narrow window.</summary>
internal sealed class ShellBody : UserControl, IDisposable
{
    /// <summary>Width below which the explorer covers the pages instead of taking their space.</summary>
    private const double CompactWidth = 800;

    /// <summary>Explorer width before the user changes it.</summary>
    private const double DefaultWidth = 290;

    /// <summary>Smallest explorer width.</summary>
    private const double SmallestWidth = 180;

    /// <summary>Smallest width of the pages beside the explorer.</summary>
    private const double SmallestPages = 360;

    /// <summary>Largest explorer width in a narrow window.</summary>
    private const double FlyoutWidth = 340;

    /// <summary>Share of a narrow window that the explorer can cover.</summary>
    private const double FlyoutShare = 0.8;

    /// <summary>Width of the splitter.</summary>
    private const double SplitterWidth = 4;

    /// <summary>Column of the pages.</summary>
    private const int PageColumn = 2;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Explorer, splitter and pages.</summary>
    private readonly Grid _grid = new() { ColumnDefinitions = new("Auto,Auto,*") };

    /// <summary>Surface of the explorer.</summary>
    private readonly Border _side;

    /// <summary>Changes the explorer width.</summary>
    private readonly GridSplitter _splitter = new() { ResizeDirection = GridResizeDirection.Columns };

    /// <summary>Covers the pages while the explorer is above them. A click closes the explorer.</summary>
    private readonly Panel _shade = new();

    /// <summary>Subscriptions to the pages and the explorer.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Whether the explorer covers the pages.</summary>
    private bool _compact;

    /// <summary>Whether the explorer is open in a narrow window.</summary>
    private bool _open;

    /// <summary>Initializes a new instance of the <see cref="ShellBody"/> class.</summary>
    /// <param name="shell">Application.</param>
    private ShellBody(AppShell shell)
    {
        _shell = shell;
        _side = new() { Child = shell.Explorer };
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscriptions.Dispose();

    /// <summary>Creates the layout.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The control.</returns>
    internal static ShellBody Create(AppShell shell)
    {
        var body = new ShellBody(shell);
        _ = Build.Paint(body._side, Border.BackgroundProperty, Palette.Chrome);
        _ = Build.Paint(body._side, Border.BorderBrushProperty, Palette.Border);
        _ = Build.Paint(body._splitter, BackgroundProperty, Palette.Line);
        _ = Build.Paint(body._shade, Panel.BackgroundProperty, Palette.Scrim);
        AutomationProperties.SetName(body._splitter, "Width of the explorer");
        body._shade.PointerPressed += (_, _) => body.CloseFlyout();
        body._splitter.DragCompleted += (_, _) => body.StoreWidth();
        body._splitter.KeyUp += (_, _) => body.StoreWidth();
        body._side.KeyDown += (_, e) =>
        {
            if (body._compact && e.Key is Key.Escape)
            {
                body.CloseFlyout();
                e.Handled = true;
            }
        };
        body._grid.Children.Add(Build.Placed(shell.Pages, 0, PageColumn));
        body._grid.Children.Add(Build.Placed(body._splitter, 0, 1));
        body._grid.Children.Add(body._shade);
        body._grid.Children.Add(body._side);
        Grid.SetColumnSpan(body._shade, PageColumn + 1);
        body.Content = body._grid;
        _ = shell.Pages.Activated.Subscribe(page =>
        {
            // The user can work in the explorer while a page becomes active by itself.
            if (page is not null && !(shell.Pages.IsQuiet && FocusFinder.IsWithin(body._side)))
            {
                body.HideFlyout();
            }
        }).DisposeWith(body._subscriptions);
        shell.ShowExplorer = body.Show;
        shell.ToggleExplorer = body.Toggle;
        body.Arrange();
        return body;
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var compact = e.NewSize.Width < CompactWidth;
        if (compact != _compact)
        {
            _compact = compact;
            _open = false;
        }

        Arrange();
    }

    /// <summary>Shows the explorer and moves the keyboard to it, unless a dialog was opened while the source was read.</summary>
    private void Show()
    {
        SetVisible(true);
        if (!_shell.Dialogs.IsOpen)
        {
            _ = _shell.Explorer.FocusList();
        }
    }

    /// <summary>Shows or hides the explorer.</summary>
    private void Toggle()
    {
        if (!_side.IsVisible)
        {
            Show();
            return;
        }

        var focused = FocusFinder.IsWithin(_side);
        SetVisible(false);
        if (focused)
        {
            _shell.Pages.FocusCurrent();
        }
    }

    /// <summary>Closes the explorer of a narrow window and returns to the pages.</summary>
    private void CloseFlyout()
    {
        HideFlyout();
        _shell.Pages.FocusCurrent();
    }

    /// <summary>Hides the explorer of a narrow window.</summary>
    private void HideFlyout()
    {
        if (_compact && _open)
        {
            SetVisible(false);
        }
    }

    /// <summary>Changes whether the explorer is visible. The choice for a wide window is remembered.</summary>
    /// <param name="visible">Whether it is visible.</param>
    private void SetVisible(bool visible)
    {
        if (_compact)
        {
            _open = visible;
        }
        else if (_shell.Settings.State.Value.Window.HidesExplorer == visible)
        {
            _shell.Settings.Update(current => current with { Layout = current.Window with { HidesExplorer = !visible } });
        }

        Arrange();
        UpdateLayout();
    }

    /// <summary>Remembers the width chosen by the user.</summary>
    private void StoreWidth()
    {
        var width = _grid.ColumnDefinitions[0].ActualWidth;
        if (!_compact && width >= SmallestWidth)
        {
            _shell.Settings.Update(current => current with { Layout = current.Window with { ExplorerWidth = width } });
        }
    }

    /// <summary>Applies the current mode.</summary>
    private void Arrange()
    {
        var window = _shell.Settings.State.Value.Window;
        var visible = _compact ? _open : !window.HidesExplorer;
        var beside = visible && !_compact;
        _side.IsVisible = visible;
        _splitter.IsVisible = beside;
        _shade.IsVisible = visible && _compact;
        Grid.SetColumnSpan(_side, _compact ? PageColumn + 1 : 1);
        _side.HorizontalAlignment = _compact ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        _side.Width = _compact ? Math.Min(FlyoutWidth, Bounds.Width * FlyoutShare) : double.NaN;
        _side.BorderThickness = new(0, 0, _compact ? 1 : 0, 0);
        _grid.ColumnDefinitions[1].Width = new(beside ? SplitterWidth : 0);
        SetWidth(beside, window.ExplorerWidth == 0 ? DefaultWidth : window.ExplorerWidth);
    }

    /// <summary>Applies the width of the explorer beside the pages.</summary>
    /// <param name="beside">Whether the explorer has a column of its own.</param>
    /// <param name="width">Preferred width.</param>
    private void SetWidth(bool beside, double width)
    {
        var column = _grid.ColumnDefinitions[0];
        if (!beside)
        {
            (column.MinWidth, column.MaxWidth, column.Width) = (0, double.PositiveInfinity, new(0));
            return;
        }

        var largest = Math.Max(SmallestWidth, Bounds.Width - SmallestPages);
        (column.MinWidth, column.MaxWidth, column.Width) = (SmallestWidth, largest, new(Math.Clamp(width, SmallestWidth, largest)));
    }
}
