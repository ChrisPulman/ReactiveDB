// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Board with the tiles of a dashboard.</summary>
internal sealed partial class DashboardView : DockPanel, IAsyncDisposable
{
    /// <summary>Space around the board.</summary>
    private const double Space = 12;

    /// <summary>Width of the text on an empty board.</summary>
    private const double TextWidth = 420;

    /// <summary>Application with the sources.</summary>
    private readonly AppShell _shell;

    /// <summary>Stored dashboards.</summary>
    private readonly DashboardStore _store;

    /// <summary>Runs the queries.</summary>
    private readonly DashboardFeed _feed;

    /// <summary>Tiles by identity.</summary>
    private readonly Dictionary<string, TileView> _tiles = [];

    /// <summary>Places the tiles.</summary>
    private readonly TilePanel _board = new();

    /// <summary>Scrolls the board.</summary>
    private readonly ScrollViewer _scroll;

    /// <summary>Text on an empty board.</summary>
    private readonly StackPanel _empty = new() { Spacing = Space, MaxWidth = TextWidth, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Tells whether the tiles run.</summary>
    private readonly TextBlock _state = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Opens another dashboard.</summary>
    private readonly DropDownButton _switch;

    /// <summary>Opens the menu.</summary>
    private readonly Button _more;

    /// <summary>Ends the subscriptions.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Opens a dashboard page.</summary>
    private readonly Action<string> _open;

    /// <summary>Open sources. The worker thread of the tiles reads them.</summary>
    private volatile IDataSession[] _sources = [];

    /// <summary>Tile below the pointer that already changed places with the dragged one, or null.</summary>
    private string? _passed;

    /// <summary>Window that can be minimized, or null.</summary>
    private Window? _window;

    /// <summary>Whether the page is closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="DashboardView"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <param name="name">Name of the dashboard.</param>
    /// <param name="open">Opens a dashboard page.</param>
    private DashboardView(AppShell shell, DashboardStore store, string name, Action<string> open)
    {
        _shell = shell;
        _store = store;
        _open = open;
        Dashboard = store.Find(name);
        _feed = new(FindSource, Receive, TimeProvider.System);
        _scroll = new() { Content = _board, Padding = new(Space) };
        _switch = new() { Content = MenuText(name) };
        _more = Build.IconAction(Icons.More, "Dashboard actions", OpenMenu);
    }

    /// <summary>Gets the displayed dashboard.</summary>
    internal Dashboard Dashboard { get; private set; }

    /// <summary>Gets the board.</summary>
    internal TilePanel Board => _board;

    /// <summary>Gets a value indicating whether the queries run.</summary>
    internal bool IsRunning => _feed.IsRunning;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;
        _store.Changed -= OnStoreChanged;
        _subscriptions.Dispose();
        await _feed.DisposeAsync();
        foreach (var tile in _tiles.Values)
        {
            tile.Dispose();
        }
    }

    /// <summary>Creates the view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <param name="name">Name of the dashboard.</param>
    /// <param name="open">Opens a dashboard page.</param>
    /// <returns>The view, which runs its queries while it is visible.</returns>
    internal static DashboardView Create(AppShell shell, DashboardStore store, string name, Action<string> open)
    {
        var view = new DashboardView(shell, store, name, open);
        view.Arrange();
        view.Load();
        return view;
    }

    /// <summary>Finds a tile.</summary>
    /// <param name="id">Identity.</param>
    /// <returns>The tile, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal TileView? Tile(string id) => _tiles.GetValueOrDefault(id);

    /// <summary>Moves the keyboard to the first tile.</summary>
    internal void FocusTiles()
    {
        var target = _board.Children.Count == 0 ? FocusFinder.First(_empty) : _board.Children[0];
        _ = target?.Focus(NavigationMethod.Tab);
    }

    /// <summary>Moves the keyboard to the nearest tile in a direction.</summary>
    /// <param name="key">Arrow key.</param>
    /// <returns>Whether a tile had the keyboard and the key was an arrow.</returns>
    internal bool HandleKey(Key key)
    {
        if (_board.Children.IndexOf(FocusFinder.Current(this) as Control ?? this) is not (>= 0 and var index))
        {
            return false;
        }

        if (Next(index, key) is not { } next)
        {
            return false;
        }

        // An arrow at the edge stays on the tile and does not scroll the page.
        var tile = _board.Children[next < 0 || next >= _board.Children.Count ? index : next];
        _ = tile.Focus(NavigationMethod.Directional);
        tile.BringIntoView();
        return true;
    }

    /// <summary>Asks for a new tile.</summary>
    /// <returns>A task that completes when the tile is stored or the dialog is closed.</returns>
    internal async Task AddAsync()
    {
        if (_sources.Length == 0)
        {
            await _shell.Dialogs.MessageAsync("Add a tile", "Open a database or data file first. A tile shows the result of a query on an open source.");
            return;
        }

        var session = _shell.Explorer.Selected?.Session ?? _sources[0];
        var tile = new DashboardTile(DashboardTile.NewId(), string.Empty, TileKind.Number, TileSource.Of(session), string.Empty);
        if (await FormDialog.ShowAsync(_shell, DashboardForms.Tile("Add a tile", "Add tile", tile, _sources, Statements(), [])) is { } values)
        {
            await StoreAsync(Dashboard.With(DashboardForms.Read(tile, values)), tile.Id);
        }
    }

    /// <summary>Runs an action of a tile.</summary>
    /// <param name="view">Tile.</param>
    /// <param name="action">Action.</param>
    /// <returns>A task that completes with the action.</returns>
    internal Task RunAsync(TileView view, TileAction action)
    {
        var tile = view.Tile;
        var index = Dashboard.IndexOf(tile.Id);
        return action switch
        {
            TileAction.Edit => EditAsync(tile),
            TileAction.Open => OpenQueryAsync(tile),
            TileAction.Connect => ConnectAsync(tile),
            TileAction.Remove => RemoveAsync(tile),
            TileAction.Refresh => RefreshAsync(tile.Id),
            TileAction.Earlier => StoreAsync(Dashboard.Move(tile.Id, index - 1), tile.Id),
            TileAction.Later => StoreAsync(Dashboard.Move(tile.Id, index + 1), tile.Id),
            _ => StoreAsync(Dashboard.With(Resize(tile, action)), tile.Id),
        };
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window is not null)
        {
            _window.PropertyChanged += OnWindowChanged;
        }

        UpdateRunning();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window is not null)
        {
            _window.PropertyChanged -= OnWindowChanged;
        }

        _window = null;
        UpdateRunning();
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
        {
            UpdateRunning();
        }
    }

    /// <summary>Writes a name on a button or in a menu, where one underscore marks an access key.</summary>
    /// <param name="name">Name of a dashboard.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string MenuText(string name) => name.Replace("_", "__", StringComparison.Ordinal);

    /// <summary>Changes the size of a tile by one cell.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="action">Direction.</param>
    /// <returns>The changed tile.</returns>
    private static DashboardTile Resize(DashboardTile tile, TileAction action) => action switch
    {
        TileAction.Wider => tile.Resize(tile.Width + 1, tile.Height),
        TileAction.Narrower => tile.Resize(tile.Width - 1, tile.Height),
        TileAction.Taller => tile.Resize(tile.Width, tile.Height + 1),
        _ => tile.Resize(tile.Width, tile.Height - 1),
    };

    /// <summary>Creates the content.</summary>
    private void Arrange()
    {
        var add = Build.Action("Add tile", "Show the result of a query on this dashboard", () => _ = AddAsync());
        var refresh = Build.IconAction(ChartIcons.Refresh, "Refresh every tile", () => _ = RefreshAsync(null));
        var bar = new DockPanel { Margin = new(Space, Build.Gap), HorizontalSpacing = Space };
        bar.Children.Add(Build.Docked(Build.Row(add, refresh, _more), Dock.Right));
        bar.Children.Add(Build.Docked(_switch, Dock.Left));
        _state.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(_state);
        _empty.Children.Add(Build.Text("Add a tile for each number, chart or table that you want to watch. You can also run a query and choose \"Add to dashboard\"."));
        var first = Build.Action("Add the first tile", "Show the result of a query on this dashboard", () => _ = AddAsync());
        Build.Emphasize(first);
        _empty.Children.Add(Build.Row(first));
        Children.Add(Build.Docked(bar, Dock.Top));
        Children.Add(new Panel { Children = { _scroll, _empty } });
        AutomationProperties.SetName(_board, "Tiles");
        AutomationProperties.SetName(_switch, "Dashboard");
        ToolTip.SetTip(_switch, "Open another dashboard");
        _switch.Click += (_, _) => OpenSwitch();
        FindSources();
        _ = _shell.Sources.Added.Subscribe(_ => FindSources()).DisposeWith(_subscriptions);
        _ = _shell.Sources.Removed.Subscribe(_ => FindSources()).DisposeWith(_subscriptions);
        _store.Changed += OnStoreChanged;
    }

    /// <summary>Shows a changed dashboard.</summary>
    /// <param name="sender">Stored dashboards.</param>
    /// <param name="name">Name of the changed dashboard.</param>
    private void OnStoreChanged(object? sender, string name)
    {
        if (name.Equals(Dashboard.Name, StringComparison.OrdinalIgnoreCase))
        {
            Load();
        }
    }

    /// <summary>Remembers the open sources.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void FindSources() => _sources = [.. _shell.Sources.Items];

    /// <summary>Shows the stored tiles and keeps the rows of known ones.</summary>
    private void Load()
    {
        Dashboard = _store.Find(Dashboard.Name);
        foreach (var (id, view) in _tiles)
        {
            if (Dashboard.IndexOf(id) >= 0)
            {
                continue;
            }

            _ = _tiles.Remove(id);
            _ = _board.Children.Remove(view);
            view.Dispose();
        }

        for (var index = 0; index < Dashboard.Tiles.Count; index++)
        {
            ShowTile(Dashboard.Tiles[index], index);
        }

        _empty.IsVisible = Dashboard.Tiles.Count == 0;
        _scroll.IsVisible = Dashboard.Tiles.Count != 0;
        _feed.Replace(Dashboard.Tiles);
        foreach (var (id, view) in _tiles)
        {
            // A changed query does not keep the rows of the earlier one.
            view.Show(_feed.State(id));
        }

        _board.InvalidateMeasure();
    }

    /// <summary>Shows a tile at its position.</summary>
    /// <param name="tile">Settings.</param>
    /// <param name="index">Position.</param>
    private void ShowTile(DashboardTile tile, int index)
    {
        if (!_tiles.TryGetValue(tile.Id, out var view))
        {
            view = CreateTile(tile);
            _tiles.Add(tile.Id, view);
            _board.Children.Insert(index, view);
            return;
        }

        view.Change(tile);
        var present = _board.Children.IndexOf(view);
        if (present != index)
        {
            // A moved control keeps the pointer and the keyboard, but an added one loses them.
            _board.Children.Move(present, index);
        }
    }

    /// <summary>Creates a tile.</summary>
    /// <param name="tile">Settings.</param>
    /// <returns>The tile.</returns>
    private TileView CreateTile(DashboardTile tile)
    {
        var view = TileView.Create(tile, _shell.Work.Report);
        view.Requested = (source, action) => _ = RunAsync(source, action);
        view.ChartChanged = (source, settings) => _ = StoreAsync(Dashboard.With(source.Tile with { Chart = settings }), null);
        view.Dragged = Drag;
        return view;
    }

    /// <summary>Finds the tile that a key leads to.</summary>
    /// <param name="index">Position of the present tile.</param>
    /// <param name="key">Pressed key.</param>
    /// <returns>The position, which can be outside of the board, or null for other keys.</returns>
    private int? Next(int index, Key key) => key switch
    {
        Key.Left => index - 1,
        Key.Right => index + 1,
        Key.Home => 0,
        Key.End => _board.Children.Count - 1,
        Key.Up or Key.Down => Beside(index, key is Key.Down),
        _ => null,
    };

    /// <summary>Finds the tile above or below another one.</summary>
    /// <param name="index">Position of the present tile.</param>
    /// <param name="isDown">Whether to look below it.</param>
    /// <returns>The position, or minus one.</returns>
    private int Beside(int index, bool isDown)
    {
        var from = _board.Children[index].Bounds;
        var (best, shortest) = (-1, double.MaxValue);
        for (var other = 0; other < _board.Children.Count; other++)
        {
            var place = _board.Children[other].Bounds;
            var distance = isDown ? place.Top - from.Bottom : from.Top - place.Bottom;
            var away = distance + Math.Abs(place.Left - from.Left);
            if (distance >= 0 && away < shortest)
            {
                (best, shortest) = (other, away);
            }
        }

        return best;
    }

    /// <summary>Finds the open source of a tile on a worker thread.</summary>
    /// <param name="source">Source of the tile.</param>
    /// <returns>The source, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private IDataSession? FindSource(TileSource source) => Array.Find(_sources, source.Fits);

    /// <summary>Shows a state that arrived on a worker thread, or a newer one, because the settings can change before it is shown.</summary>
    /// <param name="state">State.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Receive(TileState state) => Dispatcher.UIThread.Post(
        static argument =>
        {
            var (view, state) = ((DashboardView, TileState))argument!;
            if (!view._isClosed)
            {
                view.Tile(state.Id)?.Show(view._feed.State(state.Id));
            }
        },
        (this, state));

    /// <summary>Runs the queries only while a person can see the tiles.</summary>
    private void UpdateRunning()
    {
        var isSeen = IsVisible && !_isClosed && this.IsAttachedToVisualTree() && _window is not { WindowState: WindowState.Minimized };
        if (isSeen)
        {
            _feed.Resume();
        }
        else
        {
            _feed.Pause();
        }

        _state.Text = isSeen ? "Live" : "Paused";
    }

    /// <summary>Pauses the queries of a minimized window.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Changed property.</param>
    private void OnWindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty)
        {
            UpdateRunning();
        }
    }

    /// <summary>Moves or resizes a tile with the pointer.</summary>
    /// <param name="view">Tile.</param>
    /// <param name="e">Pointer.</param>
    /// <param name="isResizing">Whether the size changes.</param>
    /// <param name="isFinished">Whether the pointer was released.</param>
    private void Drag(TileView view, PointerEventArgs e, bool isResizing, bool isFinished)
    {
        var place = e.GetPosition(_board);
        var tile = view.Tile;
        var changed = Dashboard;
        if (isResizing)
        {
            var (width, height) = _board.SizeAfter(view.Pressed.Tile, place - view.Pressed.Place);
            changed = width == tile.Width && height == tile.Height ? changed : Dashboard.With(tile.Resize(width, height));
        }
        else if (_board.IndexAt(place) is var index && Reaches(tile.Id, Dashboard.Tiles[index].Id))
        {
            changed = Dashboard.Move(tile.Id, index);
        }

        // The board follows the pointer, and the file is written once at the end.
        if (isFinished)
        {
            _passed = null;
            _ = StoreAsync(changed, tile.Id);
        }
        else if (!ReferenceEquals(changed, Dashboard))
        {
            _store.Preview(changed);
        }
    }

    /// <summary>Determines whether the pointer reached another tile. A large tile can still be below the pointer after both changed places, and must not change back.</summary>
    /// <param name="dragged">Identity of the moved tile.</param>
    /// <param name="target">Identity of the tile below the pointer.</param>
    /// <returns>Whether the tiles change places.</returns>
    private bool Reaches(string dragged, string target)
    {
        if (target == _passed)
        {
            return false;
        }

        _passed = target == dragged ? null : target;
        return _passed is not null;
    }

    /// <summary>Stores the dashboard.</summary>
    /// <param name="dashboard">Changed dashboard.</param>
    /// <param name="id">Tile that keeps the keyboard, or null.</param>
    /// <returns>A task that completes when the file is written.</returns>
    private async Task StoreAsync(Dashboard dashboard, string? id)
    {
        try
        {
            var saving = _store.SaveAsync(dashboard);
            if (id is not null && Tile(id) is { } view)
            {
                UpdateLayout();
                _ = view.Focus(NavigationMethod.Tab);
                view.BringIntoView();
            }

            await saving;
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }
    }

    /// <summary>Runs tiles now.</summary>
    /// <param name="id">Tile, or null for every tile.</param>
    /// <returns>A completed task, because the results arrive later.</returns>
    private Task RefreshAsync(string? id)
    {
        _feed.Refresh(id);
        return Task.CompletedTask;
    }
}
