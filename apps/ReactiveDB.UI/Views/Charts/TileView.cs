// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>A tile with its title, content and state.</summary>
internal sealed class TileView : Border, IDisposable
{
    /// <summary>Distance that starts to move a tile.</summary>
    private const double ShortestDrag = 6;

    /// <summary>Size of the corner that changes the size.</summary>
    private const double GripSize = 14;

    /// <summary>Space inside the border.</summary>
    private const double Space = 10;

    /// <summary>Width of the chart options.</summary>
    private const double OptionsWidth = 230;

    /// <summary>Largest height of the chart options.</summary>
    private const double OptionsHeight = 380;

    /// <summary>Receives short outcomes.</summary>
    private readonly Action<string> _report;

    /// <summary>Place of the title, content and state.</summary>
    private readonly DockPanel _layout = new() { VerticalSpacing = Build.Gap };

    /// <summary>Title, which also moves the tile.</summary>
    private readonly TextBlock _title = Build.Label(string.Empty);

    /// <summary>Text of the state.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Shape in front of a problem.</summary>
    private readonly Glyph _problem = Build.Icon(ChartIcons.Warning, Palette.Changed);

    /// <summary>Opens a missing source.</summary>
    private readonly Button _connect;

    /// <summary>Opens the menu.</summary>
    private readonly Button _more;

    /// <summary>Number, chart or grid.</summary>
    private TileBody? _body;

    /// <summary>Start of a drag, or null.</summary>
    private Point? _start;

    /// <summary>Whether the drag changes the size.</summary>
    private bool _isResizing;

    /// <summary>Whether the pointer moved far enough.</summary>
    private bool _isDragging;

    /// <summary>Initializes a new instance of the <see cref="TileView"/> class.</summary>
    /// <param name="tile">Settings.</param>
    /// <param name="report">Receives short outcomes.</param>
    private TileView(DashboardTile tile, Action<string> report)
    {
        Tile = tile;
        Pressed = (tile, default);
        State = new(tile.Id);
        _report = report;
        _connect = Build.Action("Open source", "Open the source of this tile", () => Requested?.Invoke(this, TileAction.Connect));
        _more = Build.IconAction(Icons.More, "Tile actions", OpenMenu);
    }

    /// <summary>Gets the settings.</summary>
    internal DashboardTile Tile { get; private set; }

    /// <summary>Gets the displayed state.</summary>
    internal TileState State { get; private set; }

    /// <summary>Gets the content, or null before the first result.</summary>
    internal TileBody? Body => _body;

    /// <summary>Gets the text of the state.</summary>
    internal string Status => _status.Text ?? string.Empty;

    /// <summary>Gets the settings and the place on the board at the start of a drag.</summary>
    internal (DashboardTile Tile, Point Place) Pressed { get; private set; }

    /// <summary>Gets or sets the receiver of an action.</summary>
    internal Action<TileView, TileAction>? Requested { get; set; }

    /// <summary>Gets or sets the receiver of a drag: the position on the board, whether the size changes, and whether the drag ended.</summary>
    internal Action<TileView, PointerEventArgs, bool, bool>? Dragged { get; set; }

    /// <summary>Gets or sets the receiver of changed chart settings.</summary>
    internal Action<TileView, ChartSettings>? ChartChanged { get; set; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _body?.Dispose();

    /// <summary>Creates a tile.</summary>
    /// <param name="tile">Settings.</param>
    /// <param name="report">Receives short outcomes.</param>
    /// <returns>The tile without rows.</returns>
    internal static TileView Create(DashboardTile tile, Action<string> report)
    {
        var view = new TileView(tile, report);
        view.Arrange();
        view.Change(tile);
        return view;
    }

    /// <summary>Uses changed settings.</summary>
    /// <param name="tile">Settings with the same identity.</param>
    internal void Change(DashboardTile tile)
    {
        if (_body is null || tile.Kind != Tile.Kind)
        {
            if (_body is { } earlier)
            {
                _ = _layout.Children.Remove(earlier);
                earlier.Dispose();
            }

            _body = TileBody.Create(tile.Kind, _report);
            _layout.Children.Add(_body);
        }

        Tile = tile;
        _title.Text = tile.Title;
        ToolTip.SetTip(_title, $"{tile.Title}\n{tile.Source.Name}\nDrag to move the tile.");
        Show(State);
        (Parent as Layoutable)?.InvalidateMeasure();
    }

    /// <summary>Shows another state. The tile has the keyboard when the control that had it disappears, such as the button after the source was opened.</summary>
    /// <param name="state">State.</param>
    internal void Show(TileState state)
    {
        var hadKeyboard = FocusFinder.IsWithin(this);
        var isNew = !ReferenceEquals(state.Result, State.Result);
        State = state;
        if (isNew && state.Result is { } result)
        {
            _body!.Show(result);
        }

        // Old rows stay visible, because they are still useful during a problem.
        _body!.IsVisible = state.Result is not null;
        _problem.IsVisible = state.IsMissing || state.Error is not null;
        _connect.IsVisible = state.IsMissing;
        _status.Text = TileText.Status(state, Tile.Source);
        ToolTip.SetTip(_status, _status.Text);
        AutomationProperties.SetName(this, TileText.Accessible(Tile, state));
        if (hadKeyboard && FocusFinder.Current(this) is null or TopLevel)
        {
            _ = Focus(NavigationMethod.Tab);
        }
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        PaintBorder();
    }

    /// <inheritdoc/>
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        PaintBorder();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        if (!ReferenceEquals(e.Source, this))
        {
            // Escape leaves the chart or grid inside the tile.
            e.Handled = e.Key is Key.Escape && Focus(NavigationMethod.Tab);
            return;
        }

        if (Action(e.Key, e.KeyModifiers) is { } action)
        {
            Requested?.Invoke(this, action);
            e.Handled = true;
        }
        else if (e.Key is Key.Apps || (e.Key is Key.F10 && e.KeyModifiers is KeyModifiers.Shift))
        {
            OpenMenu();
            e.Handled = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            OpenMenu();
            e.Handled = true;
            return;
        }

        if (e.Handled)
        {
            return;
        }

        _ = Focus(NavigationMethod.Pointer);
        var place = e.GetPosition(this);
        _isResizing = place.X >= Bounds.Width - GripSize - Build.Gap && place.Y >= Bounds.Height - GripSize - Build.Gap;
        var isTitle = place.Y <= _title.Bounds.Height + Space + Space;
        _start = _isResizing || isTitle ? place : null;
        if (_start is not null)
        {
            Pressed = (Tile, e.GetPosition(Parent as Visual));
            e.Pointer.Capture(this);
        }

        e.Handled = true;
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_start is not { } start)
        {
            return;
        }

        var place = e.GetPosition(this);
        _isDragging |= Math.Abs(place.X - start.X) + Math.Abs(place.Y - start.Y) >= ShortestDrag;
        if (_isDragging)
        {
            Dragged?.Invoke(this, e, _isResizing, false);
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isDragging)
        {
            Dragged?.Invoke(this, e, _isResizing, true);
        }

        EndDrag();
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndDrag();
    }

    /// <summary>Finds the action of a key.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Pressed modifiers.</param>
    /// <returns>The action, or null.</returns>
    private static TileAction? Action(Key key, KeyModifiers modifiers) => (Gestures.Common(modifiers), key) switch
    {
        (KeyModifiers.None, Key.Enter) => TileAction.Open,
        (KeyModifiers.None, Key.F2) => TileAction.Edit,
        (KeyModifiers.None, _) when Gestures.IsDelete(key) => TileAction.Remove,
        (KeyModifiers.Control, Key.Left or Key.Up) => TileAction.Earlier,
        (KeyModifiers.Control, Key.Right or Key.Down) => TileAction.Later,
        (KeyModifiers.Shift, Key.Right) => TileAction.Wider,
        (KeyModifiers.Shift, Key.Left) => TileAction.Narrower,
        (KeyModifiers.Shift, Key.Down) => TileAction.Taller,
        (KeyModifiers.Shift, Key.Up) => TileAction.Shorter,
        _ => null,
    };

    /// <summary>Creates the content.</summary>
    private void Arrange()
    {
        Focusable = true;
        Background = Brushes.Transparent;
        BorderThickness = new(1);
        CornerRadius = new(Build.Gap);
        Padding = new(Space, Build.Gap, Build.Gap, Build.Gap);
        _ = Build.Paint(this, BackgroundProperty, Palette.Surface);
        PaintBorder();
        _title.FontWeight = FontWeight.SemiBold;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.Cursor = new(StandardCursorType.SizeAll);
        _status.FontSize = ChartFont.Small;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.VerticalAlignment = VerticalAlignment.Center;
        var header = new DockPanel { HorizontalSpacing = Build.Gap };
        header.Children.Add(Build.Docked(_more, Dock.Right));
        header.Children.Add(_title);
        var grip = new Panel { Width = GripSize, Height = GripSize, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Bottom };
        grip.Cursor = new(StandardCursorType.BottomRightCorner);
        grip.Children.Add(Build.Icon(ChartIcons.Grip, Palette.Muted));
        ToolTip.SetTip(grip, "Drag to change the size (Shift+Arrow keys)");
        var footer = new DockPanel { HorizontalSpacing = Build.Gap };
        footer.Children.Add(Build.Docked(grip, Dock.Right));
        footer.Children.Add(Build.Docked(_connect, Dock.Right));
        footer.Children.Add(Build.Docked(_problem, Dock.Left));
        footer.Children.Add(_status);
        _layout.Children.Add(Build.Docked(header, Dock.Top));
        _layout.Children.Add(Build.Docked(footer, Dock.Bottom));
        Child = _layout;
    }

    /// <summary>Shows whether the keyboard acts on the tile.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void PaintBorder() => _ = Build.Paint(this, BorderBrushProperty, IsKeyboardFocusWithin || IsFocused ? Palette.Accent : Palette.Line);

    /// <summary>Forgets a drag.</summary>
    private void EndDrag()
    {
        _start = null;
        _isDragging = false;
    }

    /// <summary>Opens the menu.</summary>
    private void OpenMenu()
    {
        var entries = new List<Control> { Entry("Edit…", TileAction.Edit, "F2"), Entry("Open the query", TileAction.Open, "Enter"), Entry("Refresh now", TileAction.Refresh) };
        if (Tile.Kind is TileKind.Chart && State.Result is { Chart: not null })
        {
            entries.Insert(1, Build.Command("Chart options…", OpenOptions));
        }

        entries.Add(new Separator());
        entries.Add(new MenuItem
        {
            Header = "Move and resize",
            ItemsSource = new[]
            {
                Entry("Move earlier", TileAction.Earlier, "Ctrl+Left"),
                Entry("Move later", TileAction.Later, "Ctrl+Right"),
                Entry("Wider", TileAction.Wider, "Shift+Right"),
                Entry("Narrower", TileAction.Narrower, "Shift+Left"),
                Entry("Taller", TileAction.Taller, "Shift+Down"),
                Entry("Shorter", TileAction.Shorter, "Shift+Up"),
            },
        });
        entries.Add(Entry("Remove…", TileAction.Remove, "Delete"));
        new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight, ItemsSource = entries }.ShowAt(_more);
    }

    /// <summary>Creates a menu entry.</summary>
    /// <param name="text">Text.</param>
    /// <param name="action">Action.</param>
    /// <param name="keys">Shortcut while the tile has the focus, or null.</param>
    /// <returns>The entry.</returns>
    private MenuItem Entry(string text, TileAction action, string? keys = null)
    {
        var entry = Build.Command(text, () => Requested?.Invoke(this, action));
        entry.InputGesture = keys is null ? null : KeyGesture.Parse(keys);
        return entry;
    }

    /// <summary>Opens the settings of the chart.</summary>
    private void OpenOptions()
    {
        if (State.Result is not { Chart.Settings: { } settings, Meaning: var columns })
        {
            return;
        }

        var options = new ChartOptions { Changed = changed => ChartChanged?.Invoke(this, changed) };
        options.Show(settings, columns);
        new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = new ScrollViewer { Content = options, MaxHeight = OptionsHeight, Width = OptionsWidth, Padding = new(0, 0, Space, 0) },
        }.ShowAt(_more);
        _ = options.Kind.Focus();
    }
}
