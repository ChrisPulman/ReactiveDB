// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Model;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Features.Model;

/// <summary>A diagram with its search, commands and state.</summary>
internal sealed class DiagramPane : UserControl, IDisposable
{
    /// <summary>Tables that a diagram shows before the user asks for more.</summary>
    internal const int FirstTables = 60;

    /// <summary>Width of the scale, which keeps the buttons beside it in place.</summary>
    private const double ZoomWidth = 58;

    /// <summary>Space around the bars.</summary>
    private static readonly Thickness BarMargin = new(8, 5);

    /// <summary>Subscriptions to the diagram and the source.</summary>
    private readonly MultipleDisposable _owned = [];

    /// <summary>Covers the diagram while there is nothing to show.</summary>
    private readonly DiagramMessage _message = new();

    /// <summary>Number of displayed tables.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Shows every table.</summary>
    private readonly Button _all;

    /// <summary>Shows the scale and returns to the full size.</summary>
    private readonly Button _zoom;

    /// <summary>Hides columns without keys.</summary>
    private readonly ToggleButton _keys;

    /// <summary>Displayed tables by position in the graph.</summary>
    private SortedSet<int> _shown = [];

    /// <summary>Stops the present read.</summary>
    private CancellationTokenSource? _reading;

    /// <summary>Stops the present arrangement.</summary>
    private CancellationTokenSource? _arranging;

    /// <summary>What the arrangement that runs does at its end, or null when none runs.</summary>
    private (CatalogItem? Selected, bool KeepView)? _pending;

    /// <summary>One when the source changed since the tables were read, or when they could not be read again.</summary>
    private int _stale;

    /// <summary>Whether the latest read failed. The keyboard alone does not start another one then, because it returns to the diagram again and again.</summary>
    private bool _hasFailed;

    /// <summary>Initializes a new instance of the <see cref="DiagramPane"/> class.</summary>
    /// <param name="subject">What the diagram is about.</param>
    private DiagramPane(DiagramSubject subject)
    {
        Subject = subject;
        Canvas = DiagramCanvas.Create();
        _all = Build.TipAbove(Build.Action(string.Empty, "Add every other table to the diagram", ShowAll));
        _zoom = Build.TipAbove(Build.Action(string.Empty, "Show the original size (0)", () => Canvas.SetZoom(1)));
        _zoom.Width = ZoomWidth;
        _all.IsVisible = false;
        _keys = new() { Content = "Keys only", IsChecked = subject.Memory.KeysOnly };
        ToolTip.SetTip(_keys, "Hide columns that do not belong to a key or relation");
        _keys.IsCheckedChanged += (_, _) => SetKeysOnly(_keys.IsChecked is true);
    }

    /// <summary>Gets what the diagram is about.</summary>
    internal DiagramSubject Subject { get; }

    /// <summary>Gets the drawing.</summary>
    internal DiagramCanvas Canvas { get; }

    /// <summary>Gets all tables of the source, or null while they are read.</summary>
    internal ModelGraph? Graph { get; private set; }

    /// <summary>Gets the areas visited by F6.</summary>
    internal IReadOnlyList<Control> Areas => [Search, Canvas];

    /// <summary>Gets the table that a new diagram is about, or null.</summary>
    private CatalogItem? Center => Subject.Item is { IsRelation: true } table ? table : null;

    /// <summary>Gets the search input.</summary>
    private DiagramSearch Search => field ??= new(this);

    /// <inheritdoc/>
    public void Dispose()
    {
        Stop(ref _reading);
        Stop(ref _arranging);
        _owned.Dispose();
        Canvas.Dispose();
    }

    /// <summary>Creates a diagram and starts reading its tables.</summary>
    /// <param name="subject">What the diagram is about.</param>
    /// <returns>The diagram.</returns>
    internal static DiagramPane Create(DiagramSubject subject)
    {
        var pane = new DiagramPane(subject);
        pane.Content = pane.CreateLayout();
        pane.Connect();
        _ = pane.LoadAsync();
        return pane;
    }

    /// <summary>Moves the keyboard to the diagram.</summary>
    internal void FocusCanvas() => _ = Canvas.Focus();

    /// <summary>Reads the tables again when the source changed while the diagram was hidden.</summary>
    internal void Refresh()
    {
        if (Interlocked.Exchange(ref _stale, 0) != 0)
        {
            _ = LoadAsync();
        }
    }

    /// <summary>Handles the shortcuts of the diagram.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether the diagram used the keys.</returns>
    internal bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is Key.F && modifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            Search.Open();
            return true;
        }

        if (key is not Key.F5 || modifiers is not KeyModifiers.None)
        {
            return false;
        }

        _ = LoadAsync();
        return true;
    }

    /// <summary>Shows a table and adds it to the diagram when necessary.</summary>
    /// <param name="item">Table. Nothing happens when it does not exist any more.</param>
    internal void Reveal(CatalogItem item)
    {
        if (Find(Canvas.Scene, item) is { } box)
        {
            Canvas.Select(box);
            Canvas.Reveal(box);
            KeepSelection();
        }
        else if (Graph?.Find(item) is >= 0 and var table)
        {
            Add([table], table);
        }
    }

    /// <summary>Adds tables to the diagram.</summary>
    /// <param name="tables">Positions in the graph.</param>
    /// <param name="selected">Table to select afterwards.</param>
    internal void Add(IEnumerable<int> tables, int selected) => _ = ShowAsync([.. _shown, .. tables], Graph?.Tables[selected].Item);

    /// <summary>Adds the tables that are related to one.</summary>
    /// <param name="item">Table. Nothing happens when it does not exist any more.</param>
    internal void AddRelated(CatalogItem item)
    {
        if (Graph is { } graph && graph.Find(item) is >= 0 and var table)
        {
            Add(graph.Neighbors(table), table);
        }
    }

    /// <summary>Removes a table from the diagram, but not from the source.</summary>
    /// <param name="item">Table.</param>
    internal void Hide(CatalogItem item)
    {
        SortedSet<int> rest = [.. _shown];
        if (Graph?.Find(item) is >= 0 and var table && rest.Remove(table))
        {
            _ = ShowAsync(rest, null);
        }
    }

    /// <summary>Adds every table to the diagram.</summary>
    internal void ShowAll() => _ = ShowAsync(Graph?.Choose(int.MaxValue) ?? [], null);

    /// <summary>Lets the user choose the displayed tables.</summary>
    /// <returns>Completion of the dialog.</returns>
    internal async Task ChooseAsync()
    {
        if (Graph is not { } graph)
        {
            Refuse();
        }
        else if (await TablePicker.ChooseAsync(Subject.Shell, graph, _shown) is { } chosen)
        {
            // The tables can have been read again behind the dialog, and then have other positions.
            await ShowAsync(Find(Graph, Items(graph, chosen)), null);
        }
    }

    /// <summary>Forgets the places chosen by the user and arranges the displayed tables again.</summary>
    internal void Arrange()
    {
        if (Graph is not { } graph)
        {
            Refuse();
            return;
        }

        foreach (var table in _shown)
        {
            Subject.Memory.Forget(Subject.Key, graph.Tables[table].Item);
        }

        _ = ArrangeAsync(null);
    }

    /// <summary>Says why a command that needs the tables does nothing yet.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Refuse() => Subject.Shell.Work.Report("The diagram is not shown yet. Try again when its tables were read.");

    /// <summary>Reads the tables and shows them. Nothing happens after the diagram was closed, for example while a relation was created.</summary>
    /// <returns>Completion of the work.</returns>
    internal async Task LoadAsync()
    {
        if (_owned.IsDisposed)
        {
            return;
        }

        var token = Start(ref _reading);
        Volatile.Write(ref _stale, 0);
        _hasFailed = false;
        if (Canvas.Scene is null)
        {
            _message.ShowLoading("Reading the tables…", Cancel);
        }

        try
        {
            var progress = new Progress<long>(count => _message.Report($"Reading the tables: {count.ToString("N0", CultureInfo.CurrentCulture)} definitions"));
            var (catalog, database) = (Subject.Session.Catalog!, Subject.Database);
            var graph = await Task.Run(async () => ModelGraph.Create(await catalog.DatabaseModelAsync(database, progress, token).ConfigureAwait(false)), token);
            token.ThrowIfCancellationRequested();

            // The user can have chosen other tables while these were read.
            var (known, limit) = (Displayed(), ShowsAll() ? Math.Max(FirstTables, _shown.Count) : 0);
            Graph = graph;
            _shown = Restore(graph, known ?? Subject.Memory.TablesOf(Subject.Key));

            // A diagram of all tables also shows the ones that are new or have another name.
            _shown.UnionWith(All(graph, limit));
            await (known is null ? ArrangeAsync(Center) : ArrangeAsync(null, _pending?.KeepView ?? true));
        }
        catch (Exception error)
        {
            // Another read replaced this one, or the diagram was closed.
            if (token.IsCancellationRequested)
            {
                return;
            }

            if (Canvas.Scene is null)
            {
                _message.ShowError(error, () => _ = LoadAsync());
                return;
            }

            // The user may be working in the diagram, so it stays. It is read again with F5, after the next change and when its page is shown again.
            _hasFailed = true;
            Volatile.Write(ref _stale, 1);
            Subject.Shell.Work.Report(error);
        }
    }

    /// <inheritdoc/>
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);

        // A page that is shown again gives the keyboard back to its last control. A click may start to move a table, and then the others stay where they are.
        if (e.NavigationMethod is not NavigationMethod.Pointer && !_hasFailed)
        {
            Refresh();
        }
    }

    /// <summary>Lists tables of a graph.</summary>
    /// <param name="graph">Tables.</param>
    /// <param name="tables">Positions in the graph.</param>
    /// <returns>Their entries.</returns>
    private static List<CatalogItem> Items(ModelGraph graph, SortedSet<int> tables)
    {
        var items = new List<CatalogItem>(tables.Count);
        foreach (var table in tables)
        {
            items.Add(graph.Tables[table].Item);
        }

        return items;
    }

    /// <summary>Finds tables that still exist.</summary>
    /// <param name="graph">Present tables.</param>
    /// <param name="items">Earlier tables.</param>
    /// <returns>Positions in the graph.</returns>
    private static SortedSet<int> Find(ModelGraph graph, IReadOnlyList<CatalogItem> items)
    {
        var tables = new SortedSet<int>();
        foreach (var item in items)
        {
            if (graph.Find(item) is >= 0 and var table)
            {
                _ = tables.Add(table);
            }
        }

        return tables;
    }

    /// <summary>Finds a displayed table.</summary>
    /// <param name="scene">Displayed tables, or null.</param>
    /// <param name="item">Table, or null.</param>
    /// <returns>The table, or null when it is not displayed.</returns>
    private static DiagramBox? Find(DiagramScene? scene, CatalogItem? item) => item is not null && scene?.Graph.Find(item) is >= 0 and var table ? scene.Find(table) : null;

    /// <summary>Replaces work of one kind.</summary>
    /// <param name="working">Present work of this kind.</param>
    /// <returns>Token of the new work.</returns>
    private static CancellationToken Start(ref CancellationTokenSource? working)
    {
        Stop(ref working);
        working = new();
        return working.Token;
    }

    /// <summary>Stops work of one kind.</summary>
    /// <param name="working">Present work of this kind.</param>
    private static void Stop(ref CancellationTokenSource? working)
    {
        working?.Cancel();
        working?.Dispose();
        working = null;
    }

    /// <summary>Finds the tables of an earlier diagram.</summary>
    /// <param name="graph">Present tables.</param>
    /// <param name="items">Earlier tables, or null for the first ones.</param>
    /// <returns>Positions in the graph.</returns>
    private SortedSet<int> Restore(ModelGraph graph, IReadOnlyList<CatalogItem>? items) => items is not null && Find(graph, items) is { Count: > 0 } tables ? tables : First(graph);

    /// <summary>Reports whether the diagram shows every table that it is about.</summary>
    /// <returns>Whether it does.</returns>
    private bool ShowsAll() => Graph is { } graph && All(graph, int.MaxValue) is { Count: > 0 } all && _shown.IsSupersetOf(all);

    /// <summary>Lists the tables that the diagram is about. A diagram of relations is only about those of its table.</summary>
    /// <param name="graph">Tables.</param>
    /// <param name="limit">Most tables to select.</param>
    /// <returns>Positions in the graph.</returns>
    private SortedSet<int> All(ModelGraph graph, int limit) => Subject.Item switch
    {
        { IsRelation: true } => [],
        { Kind: CatalogKind.Schema } schema => graph.Choose(limit, schema.Name),
        _ => graph.Choose(limit),
    };

    /// <summary>Selects the first tables of a new diagram.</summary>
    /// <param name="graph">Tables.</param>
    /// <returns>Positions in the graph.</returns>
    private SortedSet<int> First(ModelGraph graph) => Subject.Item switch
    {
        { IsRelation: true } table when graph.Find(table) is >= 0 and var center => graph.Around(center),
        { Kind: CatalogKind.Schema } schema => graph.Choose(FirstTables, schema.Name),
        _ => graph.Choose(FirstTables),
    };

    /// <summary>Lists the displayed tables.</summary>
    /// <returns>Tables, or null before the first ones are shown.</returns>
    private List<CatalogItem>? Displayed() => Graph is { } graph ? Items(graph, _shown) : null;

    /// <summary>Shows other tables and remembers them.</summary>
    /// <param name="tables">Positions in the graph.</param>
    /// <param name="selected">Table to select, or null.</param>
    /// <returns>Completion of the work.</returns>
    private Task ShowAsync(SortedSet<int> tables, CatalogItem? selected)
    {
        if (Graph is not { } graph)
        {
            return Task.CompletedTask;
        }

        Subject.Memory.Choose(Subject.Key, Items(graph, tables));
        _shown = tables;
        return ArrangeAsync(selected);
    }

    /// <summary>Changes whether only keys are listed.</summary>
    /// <param name="keysOnly">Whether to hide the other columns.</param>
    private void SetKeysOnly(bool keysOnly)
    {
        Subject.Memory.KeysOnly = keysOnly;
        _ = ArrangeAsync(null);
    }

    /// <summary>Arranges the displayed tables on a worker thread. A table that an earlier arrangement was about to select is still selected, unless the user selects another one before.</summary>
    /// <param name="selected">Table to select, or null.</param>
    /// <param name="keepView">Whether to keep the place and scale.</param>
    /// <returns>Completion of the work.</returns>
    private async Task ArrangeAsync(CatalogItem? selected, bool keepView = false)
    {
        if (Graph is not { } graph)
        {
            return;
        }

        var token = Start(ref _arranging);
        _pending = (selected ?? _pending?.Selected, keepView);
        var (tables, keysOnly, fonts) = (_shown, Subject.Memory.KeysOnly, Canvas.Fonts);
        var places = new Dictionary<int, Point>();
        foreach (var table in tables)
        {
            if (Subject.Memory.PlaceOf(Subject.Key, graph.Tables[table].Item) is var (x, y))
            {
                places.Add(table, new(x, y));
            }
        }

        try
        {
            var scene = await Task.Run(() => DiagramScene.Create(graph, tables, keysOnly, fonts, places, token), token);
            while (Canvas.Gesture is { } gesture)
            {
                // A table that is being dragged stays under the pointer.
                await gesture.WaitAsync(token);
            }

            token.ThrowIfCancellationRequested();
            Show(scene, keepView, keepView || (places.Count != 0 && Canvas.Scene is not null));
            Describe(graph, scene);
        }
        catch (OperationCanceledException)
        {
            // Another arrangement replaced this one, or the diagram was closed.
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _pending = null;
            }
        }
    }

    /// <summary>Shows arranged tables and selects the one that was asked for.</summary>
    /// <param name="scene">Tables.</param>
    /// <param name="isRefresh">Whether the same diagram is shown again.</param>
    /// <param name="keepView">Whether to keep the place and scale.</param>
    private void Show(DiagramScene scene, bool isRefresh, bool keepView)
    {
        var selected = _pending?.Selected;
        var wasInView = isRefresh && IsInView(Canvas.Selected);
        Canvas.Show(scene, keepView);
        if (Find(scene, selected) is { } box)
        {
            Canvas.Select(box);
            if (keepView || Canvas.Zoom < DiagramPainter.DetailZoom)
            {
                Canvas.Reveal(box);
            }
        }
        else if (wasInView && Canvas.Selected is { } current && !IsInView(current))
        {
            // The selected table has another place now.
            Canvas.Reveal(current);
        }
    }

    /// <summary>Reports whether a part of a table is visible.</summary>
    /// <param name="box">Table, or null.</param>
    /// <returns>Whether it is.</returns>
    private bool IsInView(DiagramBox? box) => box is not null && Canvas.VisibleArea.Intersects(box.Bounds);

    /// <summary>Remembers where every table is, so that nothing else moves after the user arranged a part of the diagram.</summary>
    /// <param name="moved">Table that the user moved.</param>
    private void Remember(DiagramBox moved)
    {
        if (_pending is { } pending)
        {
            // The tables are being arranged with their earlier places. Only the moved one has its final place.
            Subject.Memory.Move(Subject.Key, moved.Model.Item, moved.Position.X, moved.Position.Y);
            _ = ArrangeAsync(pending.Selected, pending.KeepView);
            return;
        }

        foreach (var box in Canvas.Scene!.Boxes)
        {
            Subject.Memory.Move(Subject.Key, box.Model.Item, box.Position.X, box.Position.Y);
        }
    }

    /// <summary>Counts the displayed tables. The diagram takes the keyboard from a button that disappears.</summary>
    /// <param name="graph">All tables.</param>
    /// <param name="scene">Displayed tables.</param>
    private void Describe(ModelGraph graph, DiagramScene scene)
    {
        var total = graph.Choose(int.MaxValue).Count;
        var hidden = total - scene.Boxes.Count;
        var tables = hidden > 0
            ? $"{scene.Boxes.Count.ToString("N0", CultureInfo.CurrentCulture)} of {StatusText.Count(total, "table")}"
            : StatusText.Count(scene.Boxes.Count, "table");
        _status.Text = $"{tables}, {StatusText.Count(scene.Lines.Count, "relation")}";
        _all.Content = $"Show all {total.ToString("N0", CultureInfo.CurrentCulture)}";
        var losesFocus = (hidden <= 0 && FocusFinder.IsWithin(_all)) || (scene.Boxes.Count != 0 && FocusFinder.IsWithin(_message));
        _all.IsVisible = hidden > 0;
        Search.Refresh();
        if (scene.Boxes.Count != 0)
        {
            _message.Clear();
        }
        else if (total == 0)
        {
            _message.ShowText("There are no tables yet. Create or import a table, then show the diagram again.", "Refresh", "Read the tables again (F5)", () => _ = LoadAsync());
        }
        else
        {
            _message.ShowText("No table is chosen.", "Choose tables…", "Choose the tables of the diagram", () => _ = ChooseAsync());
        }

        if (losesFocus)
        {
            FocusCanvas();
        }
    }

    /// <summary>Stops reading and arranging at the request of the user.</summary>
    private void Cancel()
    {
        Stop(ref _reading);
        Stop(ref _arranging);
        _message.ShowText("The tables were not read.", "Read again", "Read the tables of this source", () => _ = LoadAsync());
    }

    /// <summary>Keeps the selection of the user, which is newer than the one that the present arrangement was asked for.</summary>
    private void KeepSelection()
    {
        if (_pending is { } pending)
        {
            _pending = pending with { Selected = null };
        }
    }

    /// <summary>Follows the drawing and the source.</summary>
    private void Connect()
    {
        var (shell, session) = (Subject.Shell, Subject.Session);
        var actions = new DiagramActions(this);
        Canvas.CanRelate = actions.CanRelate;
        Canvas.Menu = actions.Menu;
        Canvas.SelectsFirst = () => _pending?.Selected is null;
        AutomationProperties.SetName(Canvas, Subject.Item is null ? $"Diagram of {session.Name}" : $"Diagram of {Subject.Item.Name}");
        _ = Canvas.Opened.Subscribe(box => _ = shell.OpenAsync(session, box.Model.Item)).DisposeWith(_owned);
        _ = Canvas.Moved.Subscribe(Remember).DisposeWith(_owned);
        _ = Canvas.SelectionChanged.Subscribe(_ => KeepSelection()).DisposeWith(_owned);
        _ = Canvas.Zoomed.Subscribe(zoom => _zoom.Content = zoom.ToString("P0", CultureInfo.CurrentCulture)).DisposeWith(_owned);
        _ = Canvas.RelationDrawn.Subscribe(drop => _ = RelationForm.ShowAsync(this, drop)).DisposeWith(_owned);
        _ = session.Changes?.Subscribe(_ => Volatile.Write(ref _stale, 1)).DisposeWith(_owned);
        _ = shell.Refreshed.Subscribe(OnRefreshed).DisposeWith(_owned);
    }

    /// <summary>Follows changes that the application made, because servers and SQLite files do not report them. A hidden diagram waits until it is shown.</summary>
    /// <param name="session">Changed source.</param>
    private void OnRefreshed(IDataSession session)
    {
        if (!ReferenceEquals(session, Subject.Session))
        {
            return;
        }

        Volatile.Write(ref _stale, 1);
        if (IsEffectivelyVisible)
        {
            Refresh();
        }
    }

    /// <summary>Creates the bars and the drawing.</summary>
    /// <returns>The layout.</returns>
    private DockPanel CreateLayout()
    {
        var save = Build.Action("Save image…", "Save the diagram as an image", static () => { });
        save.Flyout = new MenuFlyout
        {
            ItemsSource = new Control[]
            {
                Build.Command("SVG image…", () => _ = DiagramExport.SaveSvgAsync(this)),
                Build.Command("PNG image…", () => _ = DiagramExport.SavePngAsync(this)),
            },
        };
        var bar = new WrapPanel { Margin = BarMargin, ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        bar.Children.AddRange(
        [
            Search,
            Build.Action("Tables…", "Choose the tables of the diagram", () => _ = ChooseAsync()),
            _keys,
            Build.Action("Arrange", "Place the tables automatically again", Arrange),
            save,
        ]);
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var buttons = Build.Row(
            Build.TipAbove(Build.Action("−", "Make the diagram smaller (-)", () => Canvas.SetZoom(Canvas.Zoom / DiagramCanvas.ZoomStep))),
            _zoom,
            Build.TipAbove(Build.Action("+", "Make the diagram larger (+)", () => Canvas.SetZoom(Canvas.Zoom * DiagramCanvas.ZoomStep))),
            Build.TipAbove(Build.Action("Fit", "Show the whole diagram (Home)", Canvas.Fit)));
        AutomationProperties.SetName(buttons.Children[0], "Zoom out");
        AutomationProperties.SetName(buttons.Children[2], "Zoom in");
        var footer = new DockPanel { Margin = BarMargin, HorizontalSpacing = Build.Gap };
        footer.Children.Add(Build.Docked(buttons, Dock.Right));
        footer.Children.Add(Build.Docked(_all, Dock.Right));
        footer.Children.Add(_status);
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(bar, Dock.Top));
        layout.Children.Add(Build.Docked(footer, Dock.Bottom));
        layout.Children.Add(new Panel { Children = { Canvas, _message }, VerticalAlignment = VerticalAlignment.Stretch });
        return layout;
    }
}
