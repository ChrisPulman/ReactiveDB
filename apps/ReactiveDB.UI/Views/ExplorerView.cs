// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>Open sources and their catalogs with a search box, shown in a virtualized list.</summary>
internal sealed class ExplorerView : UserControl, IDisposable
{
    /// <summary>Text shown before a source is open.</summary>
    private const string Introduction = "Open sources and their tables appear here.";

    /// <summary>Largest number of search results.</summary>
    private const int SearchLimit = 200;

    /// <summary>Distance that turns a press into a drag.</summary>
    private const double DragDistance = 6;

    /// <summary>Quiet period before names are searched.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>Pause that starts a new word while letters are typed in the list.</summary>
    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(1);

    /// <summary>Open sources.</summary>
    private readonly ExplorerTree _tree;

    /// <summary>Search results.</summary>
    private readonly AvaloniaList<ExplorerNode> _found = [];

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { BorderThickness = default, Background = Avalonia.Media.Brushes.Transparent };

    /// <summary>Search box.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Search tables and columns" };

    /// <summary>Clears the search.</summary>
    private readonly Button _clear;

    /// <summary>Introduction or search summary.</summary>
    private readonly TextBlock _message = Build.Text(Introduction, Palette.Muted);

    /// <summary>Waits until typing pauses.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = SearchDelay };

    /// <summary>Stops the current search.</summary>
    private CancellationTokenSource? _searching;

    /// <summary>Latest search, which can still be running.</summary>
    private Task _finding = Task.CompletedTask;

    /// <summary>Text whose matches are listed.</summary>
    private string _foundText = string.Empty;

    /// <summary>Number of times that the Enter key has asked for the best match. Only the latest one opens it.</summary>
    private int _openings;

    /// <summary>Letters typed in the list.</summary>
    private string _typed = string.Empty;

    /// <summary>Time of the last typed letter.</summary>
    private long _typedAt;

    /// <summary>Press that can become a drag.</summary>
    private PointerPressedEventArgs? _pressed;

    /// <summary>Whether Shift+F10 is held. Its menu opens when F10 is released, even when Shift was released before.</summary>
    private bool _opensMenu;

    /// <summary>Entry that got another name after the catalog was read, or null. Its row still has the old name.</summary>
    private (IDataSession Session, CatalogItem Before, CatalogItem After)? _renamed;

    /// <summary>Initializes a new instance of the <see cref="ExplorerView"/> class.</summary>
    private ExplorerView() => (_tree, _clear) = (new(KeepRow), Build.IconAction(Icons.Close, "Clear the search", ClearSearch));

    /// <summary>Gets entries opened with Enter or a double-click that are not containers.</summary>
    internal Signal<ExplorerNode> Activated { get; } = new();

    /// <summary>Gets or sets the context menu of an entry.</summary>
    internal Func<ExplorerNode, IReadOnlyList<Control>>? Commands { get; set; }

    /// <summary>Gets or sets the action of the keys F2 and Delete for an entry. It returns whether the key was used.</summary>
    internal Func<ExplorerNode, Key, bool>? KeyCommand { get; set; }

    /// <summary>Gets or sets a function that creates the text inserted when an entry is dropped on an editor.</summary>
    internal Func<ExplorerNode, string>? DragText { get; set; }

    /// <summary>Gets or sets a function that finds the catalog search of a source. Without one, the entries that were already read are searched.</summary>
    internal Func<IDataSession, CatalogSearch?>? Search { get; set; }

    /// <summary>Gets the selected entry.</summary>
    internal ExplorerNode? Selected => _list.SelectedItem is ExplorerNode { Role: NodeRole.Entry } node ? node : null;

    /// <summary>Gets the visible entries of the open sources, without search results.</summary>
    internal IReadOnlyList<ExplorerNode> Nodes => _tree.Nodes;

    /// <summary>Gets the search results.</summary>
    internal IReadOnlyList<ExplorerNode> Found => _found;

    /// <summary>Gets the list.</summary>
    internal ListBox List => _list;

    /// <summary>Gets a value indicating whether search results replace the tree.</summary>
    internal bool IsSearching => ReferenceEquals(_list.ItemsSource, _found);

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Stop();
        _searching?.Cancel();
        _searching?.Dispose();
        _searching = null;
        _tree.Dispose();
        Activated.Dispose();
    }

    /// <summary>Creates the explorer.</summary>
    /// <returns>The view.</returns>
    internal static ExplorerView Create()
    {
        var view = new ExplorerView();
        view.ConnectList();
        view.ConnectSearch();
        view._message.Margin = new(Build.Gap);
        var layout = new DockPanel { Margin = new(Build.Gap, 0, 0, 0), VerticalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(view._search, Dock.Top));
        layout.Children.Add(Build.Docked(view._message, Dock.Top));
        layout.Children.Add(view._list);
        view.Content = layout;
        view.Arrange();
        return view;
    }

    /// <summary>Adds an open source, reads its first level and scrolls to it, because other sources can fill the list.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="isBusy">Whether the user has continued with something else while the source was opened. The search, the marked entry and the scroll position then stay.</param>
    /// <returns>Completion of the first read.</returns>
    internal async Task AddAsync(IDataSession session, bool isBusy = false)
    {
        if (isBusy)
        {
            var added = _tree.Add(session);
            if (!IsSearching)
            {
                // Commands need a source, and the first one takes the place of nothing.
                _list.SelectedItem ??= added;
                Arrange();
            }

            await _tree.ExpandAsync(added);
            return;
        }

        ClearSearch();
        var node = _tree.Add(session);
        _list.SelectedItem = node;
        Arrange();
        await _tree.ExpandAsync(node);
        if (IsSearching || _list.SelectedItem != node || _tree.Nodes.Count == 0)
        {
            return;
        }

        // A new source is the last one. Its name stays visible when its entries do not fit. Without a layout, the list would create the rows that fit a second time.
        _list.UpdateLayout();
        _list.ScrollIntoView(_tree.Nodes[^1]);
        _list.ScrollIntoView(node);
    }

    /// <summary>Finds the relation of a source that has exactly one.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>The relation, or null. A schema or database that was not read yet can hold more.</returns>
    internal ExplorerNode? OnlyRelation(IDataSession session)
    {
        ExplorerNode? only = null;
        foreach (var node in _tree.Nodes)
        {
            if (!ReferenceEquals(node.Session, session))
            {
                continue;
            }

            var isUnread = node is { Kind: CatalogKind.Schema or CatalogKind.Database, State.Value: NodeState.Collapsed };
            if (!isUnread && node.Item is not { IsRelation: true })
            {
                continue;
            }

            if (isUnread || only is not null)
            {
                return null;
            }

            only = node;
        }

        return only;
    }

    /// <summary>Finds a table that is already visible.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="name">Table name, compared without case because some engines change it.</param>
    /// <param name="schema">Schema, or null for the default one.</param>
    /// <returns>The table, or null.</returns>
    internal CatalogItem? FindTable(IDataSession session, string name, string? schema = null)
    {
        foreach (var node in _tree.Nodes)
        {
            if (ReferenceEquals(node.Session, session)
                && node.Item is { Kind: CatalogKind.Table } item
                && string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)
                && RelationList.IsIn(session, item, schema))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Removes a source. The typed text and the matches in other sources stay, because closing can take a while.</summary>
    /// <param name="session">Source being closed.</param>
    internal void Remove(IDataSession session)
    {
        var (place, focused) = (_tree.Root(session) is { } root ? _tree.Nodes.IndexOf(root) : 0, FocusFinder.IsWithin(_list));
        _tree.Remove(session);
        _renamed = ReferenceEquals(_renamed?.Session, session) ? null : _renamed;
        if (_tree.Nodes.Count == 0)
        {
            ClearSearch();
        }
        else if (IsSearching)
        {
            place = Math.Max(0, _list.SelectedIndex);
            RemoveFound(session);
        }

        if (!focused || _list.SelectedItem is not null)
        {
            return;
        }

        // The keyboard moves to the next source, or to the next match.
        _list.SelectedIndex = Math.Min(place, _list.ItemCount - 1);
        if (!IsSearching && _tree.Nodes.Count != 0)
        {
            _list.SelectedItem = _tree.Root(((ExplorerNode)_list.SelectedItem!).Session);
        }

        _ = FocusList();
    }

    /// <summary>Lets the row of an entry with another name stand for the new name until the catalog is read again. If it is still selected then, the new row is selected.</summary>
    /// <param name="session">Source.</param>
    /// <param name="before">Entry with its old name.</param>
    /// <param name="after">Entry with its new name.</param>
    internal void Rename(IDataSession session, CatalogItem before, CatalogItem after) => _renamed = (session, before, after);

    /// <summary>Reads a changed catalog again and keeps expansion, selection and scroll position.</summary>
    /// <param name="session">Changed source.</param>
    /// <returns>Completion of the read.</returns>
    internal async Task RefreshAsync(IDataSession session)
    {
        await _tree.RefreshAsync(session);
        if (_renamed is { } renamed && _tree.Find(renamed.Session, renamed.Before) is null)
        {
            _renamed = null;
        }
    }

    /// <summary>Expands or collapses an entry.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Completion of any catalog read.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task ToggleAsync(ExplorerNode node) => _tree.ToggleAsync(node);

    /// <summary>Selects a visible entry without moving the keyboard. An entry that is not visible selects its source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Catalog item, or null for the source.</param>
    internal void Select(IDataSession session, CatalogItem? item)
    {
        if (IsSearching || (item is null && ReferenceEquals(Selected?.Session, session)))
        {
            return;
        }

        if ((_tree.Find(session, item) ?? FindRenamed(session, item) ?? _tree.Root(session)) is not { } node)
        {
            return;
        }

        _list.SelectedItem = node;
        _list.ScrollIntoView(node);
    }

    /// <summary>Moves the keyboard to the search box and selects its text.</summary>
    internal void FocusSearch()
    {
        _ = _search.Focus(NavigationMethod.Tab);
        _search.SelectAll();
    }

    /// <summary>Moves the keyboard to the selected row.</summary>
    /// <returns>Whether the list has rows.</returns>
    internal bool FocusList()
    {
        if (_list.ItemCount == 0)
        {
            return _search.Focus(NavigationMethod.Tab);
        }

        _list.SelectedIndex = Math.Max(0, _list.SelectedIndex);
        _list.ScrollIntoView(_list.SelectedIndex);
        UpdateLayout();
        return _list.ContainerFromIndex(_list.SelectedIndex)?.Focus(NavigationMethod.Tab) is true;
    }

    /// <summary>Shows the tree again.</summary>
    internal void ClearSearch()
    {
        _timer.Stop();
        _searching?.Cancel();
        _search.Text = string.Empty;
        ShowTree();
    }

    /// <summary>Changes the rows below an entry. When the marked row disappears, the one that takes its place is marked and receives the keyboard.</summary>
    /// <param name="parent">Entry above the changed rows.</param>
    /// <param name="change">Changes the rows.</param>
    private void KeepRow(ExplorerNode parent, Action change)
    {
        // The user can select another entry or start to type while a slow catalog is read, so this looks at the last moment.
        var (row, index, focused) = (IsSearching ? null : _list.SelectedItem as ExplorerNode, _list.SelectedIndex, FocusFinder.IsWithin(_list));
        var successor = NewName(row);
        change();
        if (row is null || _tree.Nodes.Contains(row))
        {
            return;
        }

        _list.SelectedItem = (successor is null ? null : _tree.Find(row.Session, successor)) ?? (row.Role is NodeRole.Entry ? _tree.Find(row.Session, row.Path) : null) ?? _tree.Near(parent, index);
        if (focused)
        {
            _ = FocusList();
        }
    }

    /// <summary>Gets the entry with its new name that a row stands for.</summary>
    /// <param name="node">Row, or null.</param>
    /// <returns>The entry, or null when the row has the present name.</returns>
    private CatalogItem? NewName(ExplorerNode? node) => node is not null && _renamed is { } names && _tree.Find(names.Session, names.Before) == node ? names.After : null;

    /// <summary>Finds the row that still has the old name of an entry, or of the table or schema that contains the entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry with its new name, or null for the source.</param>
    /// <returns>The row, or null.</returns>
    private ExplorerNode? FindRenamed(IDataSession session, CatalogItem? item)
    {
        if (item is null || _renamed is not { } renamed || !ReferenceEquals(renamed.Session, session))
        {
            return null;
        }

        var after = renamed.After;
        var isInside = after.Kind is CatalogKind.Schema ? item.Schema == after.Name : after.IsRelation && item.Owner == after.Name && item.Schema == after.Schema;
        return isInside || DesignCatalog.IsSame(item, after) ? _tree.Find(session, renamed.Before) : null;
    }

    /// <summary>Connects the list to its events.</summary>
    private void ConnectList()
    {
        _list.Classes.Add(AppStyles.Dense);
        _list.ItemsSource = _tree.Nodes;
        _list.IsTextSearchEnabled = false;
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        _list.ItemTemplate = new FuncDataTemplate<ExplorerNode>((_, _) => ExplorerRow.Create(node => _ = _tree.ToggleAsync(node), Retry), true);
        _list.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Control)?.DataContext is ExplorerNode tapped)
            {
                Activate(tapped);
            }
        };
        _list.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        _list.AddHandler(KeyUpEvent, OnKeyReleased, RoutingStrategies.Tunnel);
        _list.AddHandler(TextInputEvent, OnTyped, RoutingStrategies.Tunnel);
        _list.AddHandler(PointerPressedEvent, (_, e) => _pressed = e.GetCurrentPoint(_list).Properties.IsLeftButtonPressed ? e : null, RoutingStrategies.Tunnel);
        _list.AddHandler(PointerReleasedEvent, (_, _) => _pressed = null, RoutingStrategies.Tunnel);
        _list.AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        _list.ContextRequested += OnContextRequested;
        AutomationProperties.SetName(_list, "Explorer");
    }

    /// <summary>Connects the search box to its events.</summary>
    private void ConnectSearch()
    {
        AutomationProperties.SetName(_search, "Search tables and columns");
        ToolTip.SetTip(_search, Gestures.Local("Find a table, view or column by name (Ctrl+P)"));
        _search.InnerRightContent = _clear;
        _search.TextChanged += (_, _) => OnSearchChanged();
        _search.AddHandler(KeyDownEvent, OnSearchKey, RoutingStrategies.Tunnel);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            _finding = FindAsync();
        };
    }

    /// <summary>Shows the introduction while no source is open.</summary>
    private void Arrange()
    {
        _clear.IsVisible = !string.IsNullOrEmpty(_search.Text);
        _message.IsVisible = IsSearching || _tree.Nodes.Count == 0;
        _message.Text = Introduction;
    }

    /// <summary>Waits for a pause before it searches.</summary>
    private void OnSearchChanged()
    {
        _timer.Stop();
        _searching?.Cancel();
        if (string.IsNullOrWhiteSpace(_search.Text))
        {
            ShowTree();
            return;
        }

        _clear.IsVisible = true;
        _timer.Start();
    }

    /// <summary>Replaces the search results with the tree.</summary>
    private void ShowTree()
    {
        if (IsSearching)
        {
            var found = Selected;
            _list.ItemsSource = _tree.Nodes;
            foreach (var node in _found)
            {
                node.Dispose();
            }

            _found.Clear();
            _foundText = string.Empty;
            if (found is not null)
            {
                Select(found.Session, found.Item);
            }
        }

        Arrange();
    }

    /// <summary>Shows matches in place of the earlier ones or of the tree.</summary>
    /// <param name="text">Text that the names contain.</param>
    /// <param name="found">Matching entries.</param>
    private void ShowFound(string text, List<ExplorerNode> found)
    {
        // The user can have moved to the matches of an earlier text, or to the tree, while a slow source is searched.
        var focused = FocusFinder.IsWithin(_list);
        var chosen = focused ? Selected : null;
        _list.ItemsSource = null;
        _found.Clear();
        _found.AddRange(found);
        _foundText = text;
        _list.ItemsSource = _found;
        _list.SelectedIndex = found.Count == 0 ? -1 : Math.Max(0, found.FindIndex(node => node.Path == chosen?.Path && ReferenceEquals(node.Session, chosen.Session)));
        ShowCount();
        if (focused)
        {
            _ = FocusList();
        }
    }

    /// <summary>Displays the number of matches.</summary>
    private void ShowCount()
    {
        Arrange();
        _message.Text = _found.Count switch
        {
            0 => $"No table or column contains \"{_foundText}\".",
            1 => "1 match",
            >= SearchLimit => $"First {_found.Count:N0} matches. Type more letters to find others.",
            _ => $"{_found.Count:N0} matches",
        };
    }

    /// <summary>Removes the matches of a source that closes.</summary>
    /// <param name="session">Source.</param>
    private void RemoveFound(IDataSession session)
    {
        for (var index = _found.Count - 1; index >= 0; index--)
        {
            var node = _found[index];
            if (!ReferenceEquals(node.Session, session))
            {
                continue;
            }

            _found.RemoveAt(index);
            node.Dispose();
        }

        ShowCount();
    }

    /// <summary>Lists the entries whose names contain the typed text.</summary>
    /// <returns>Completion of the search.</returns>
    private async Task FindAsync()
    {
        var text = _search.Text?.Trim() ?? string.Empty;
        _searching?.Dispose();
        _searching = new();
        var token = _searching.Token;
        List<ExplorerNode> found;
        try
        {
            found = await FindAsync(text, token);
        }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                _message.Text = ErrorText.For(error);
                _message.IsVisible = true;
            }

            return;
        }

        if (!token.IsCancellationRequested && text.Length != 0)
        {
            ShowFound(text, found);
        }
    }

    /// <summary>Searches every open source.</summary>
    /// <param name="text">Text that names must contain.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Matching entries.</returns>
    private async Task<List<ExplorerNode>> FindAsync(string text, CancellationToken cancellationToken)
    {
        var roots = new List<IDataSession>();
        foreach (var node in _tree.Nodes)
        {
            if (node.Depth == 0)
            {
                roots.Add(node.Session);
            }
        }

        var found = new List<ExplorerNode>();
        foreach (var session in roots)
        {
            var limit = SearchLimit - found.Count;
            foreach (var item in await FindAsync(session, text, limit, cancellationToken))
            {
                var place = item.Owner ?? item.Schema;
                found.Add(new(session, item, 0) { Context = place is null ? session.Name : $"in {place}, {session.Name}" });
            }
        }

        // A source can close while the next one is searched.
        _ = found.RemoveAll(node => _tree.Root(node.Session) is null);
        return found;
    }

    /// <summary>Searches one source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="text">Text that names must contain.</param>
    /// <param name="limit">Largest number of results.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Matching entries, or none when the source closes during the search.</returns>
    private async Task<List<CatalogItem>> FindAsync(IDataSession session, string text, int limit, CancellationToken cancellationToken)
    {
        if (Search?.Invoke(session) is not { } search)
        {
            return FindRead(session, text, limit);
        }

        try
        {
            return await Task.Run(() => search(text, limit, cancellationToken).Take(limit).ToListAsync(cancellationToken).AsTask(), cancellationToken);
        }
        catch (Exception) when (_tree.Root(session) is null)
        {
            return [];
        }
    }

    /// <summary>Searches the entries that were already read.</summary>
    /// <param name="session">Source.</param>
    /// <param name="text">Text that names must contain.</param>
    /// <param name="limit">Largest number of results.</param>
    /// <returns>Matching entries.</returns>
    private List<CatalogItem> FindRead(IDataSession session, string text, int limit)
    {
        var found = new List<CatalogItem>();
        foreach (var node in _tree.Nodes)
        {
            if (found.Count < limit
                && ReferenceEquals(node.Session, session)
                && node.Item is { Kind: not CatalogKind.Folder } item
                && item.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                found.Add(item);
            }
        }

        return found;
    }

    /// <summary>Moves from the search box to the results.</summary>
    /// <param name="sender">Search box.</param>
    /// <param name="e">Key details.</param>
    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when !string.IsNullOrEmpty(_search.Text):
            {
                ClearSearch();
                break;
            }

            case Key.Down:
            {
                _ = FocusList();
                break;
            }

            case Key.Enter:
            {
                _ = OpenFirstAsync();
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Opens the best match when the matches of the typed text are listed, which can take a while. Text that is typed after the key takes it back.</summary>
    /// <returns>Completion of the search.</returns>
    private async Task OpenFirstAsync()
    {
        _openings++;
        var (request, text) = (_openings, _search.Text?.Trim());
        if (_timer.IsEnabled)
        {
            _timer.Stop();
            _finding = FindAsync();
        }

        var isListed = _finding.IsCompleted;
        await _finding;
        if (request != _openings || !IsSearching || _foundText != text || text != _search.Text?.Trim() || _found.Count == 0)
        {
            return;
        }

        // The user can have moved to another match while a slow source was searched. The key was pressed for the best one.
        Activate(isListed ? _list.SelectedItem as ExplorerNode : _found[0]);
    }

    /// <summary>Opens an entry, or toggles a container.</summary>
    /// <param name="node">Row, or null when none is marked.</param>
    private void Activate(ExplorerNode? node)
    {
        if (node is { Role: NodeRole.Failure })
        {
            Retry(node);
            return;
        }

        if (node is not { Role: NodeRole.Entry })
        {
            return;
        }

        if (node.HasChildren && node.Item is not { IsRelation: true })
        {
            _ = _tree.ToggleAsync(node);
        }
        else
        {
            Activated.OnNext(node);
        }
    }

    /// <summary>Reads the children of the entry above a failure again.</summary>
    /// <param name="failure">Failure row.</param>
    private void Retry(ExplorerNode failure)
    {
        if (_tree.Parent(failure) is not { } parent)
        {
            return;
        }

        // The failure disappears at once, together with the button.
        _list.SelectedItem = parent;
        _ = FocusList();
        _ = _tree.ExpandAsync(parent);
    }

    /// <summary>Handles tree navigation before the list moves its selection.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        // Avalonia knows Shift+F10 only on Windows, and macOS has no such key.
        _opensMenu = e is { Key: Key.F10, KeyModifiers: KeyModifiers.Shift } && !OperatingSystem.IsMacOS();
        if (e.KeyModifiers != KeyModifiers.None || _list.SelectedItem is not ExplorerNode node)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
            {
                Activate(node);
                break;
            }

            case Key.Left or Key.Right:
            {
                e.Handled = Navigate(node, e.Key is Key.Right);
                return;
            }

            case Key.F2:
            {
                e.Handled = Selected is not null && KeyCommand?.Invoke(node, Key.F2) is true;
                return;
            }

            case var key when Gestures.IsDelete(key):
            {
                e.Handled = Selected is not null && KeyCommand?.Invoke(node, Key.Delete) is true;
                return;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Opens the menu of the marked entry when F10 is released after Shift+F10. The key is used then, so that no second menu opens where Avalonia knows it as well.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnKeyReleased(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.F10 || !_opensMenu)
        {
            return;
        }

        _opensMenu = false;
        e.Handled = OpenMenu(false);
    }

    /// <summary>Expands an entry or moves to its first child, or collapses it or moves to its parent.</summary>
    /// <param name="node">Entry.</param>
    /// <param name="forward">Whether to go deeper.</param>
    /// <returns>Whether anything changed.</returns>
    private bool Navigate(ExplorerNode node, bool forward)
    {
        // A failed or loading entry already has a row below it.
        var expanded = node.State.Value is not NodeState.Collapsed;
        switch (forward, expanded)
        {
            case (true, false) when node.HasChildren:
            {
                _ = _tree.ExpandAsync(node);
                return true;
            }

            case (false, true):
            {
                _tree.Collapse(node);
                return true;
            }

            case (true, true):
            {
                MoveTo(_list.SelectedIndex + 1);
                return true;
            }

            default:
            {
                var parent = forward ? null : _tree.Parent(node);
                MoveTo(parent is null ? -1 : _tree.Nodes.IndexOf(parent));
                return parent is not null;
            }
        }
    }

    /// <summary>Selects a row and moves the keyboard to it.</summary>
    /// <param name="index">Row.</param>
    private void MoveTo(int index)
    {
        if (index < 0 || index >= _list.ItemCount)
        {
            return;
        }

        _list.SelectedIndex = index;
        _ = FocusList();
    }

    /// <summary>Selects the next row whose name starts with the typed letters.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Typed text.</param>
    private void OnTyped(object? sender, TextInputEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || _list.ItemsSource is not AvaloniaList<ExplorerNode> nodes)
        {
            return;
        }

        var continues = _typed.Length != 0 && Stopwatch.GetElapsedTime(_typedAt) < TypingPause;
        _typed = continues ? _typed + e.Text : e.Text;
        _typedAt = Stopwatch.GetTimestamp();
        e.Handled = true;

        // The first letter moves on, and further letters can keep the current row.
        var start = Math.Max(0, _list.SelectedIndex) + (continues ? 0 : 1);
        var step = 0;
        while (step < nodes.Count && !nodes[(start + step) % nodes.Count].Name.StartsWith(_typed, StringComparison.CurrentCultureIgnoreCase))
        {
            step++;
        }

        MoveTo(step == nodes.Count ? -1 : (start + step) % nodes.Count);
    }

    /// <summary>Starts a drag after the pointer has moved far enough.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Pointer details.</param>
    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } pressed || (pressed.Source as Control)?.DataContext is not ExplorerNode { Item: not null } node || DragText is null)
        {
            return;
        }

        var distance = e.GetPosition(_list) - pressed.GetPosition(_list);
        if (Math.Abs(distance.X) + Math.Abs(distance.Y) < DragDistance)
        {
            return;
        }

        _pressed = null;
        var item = new DataTransferItem();
        item.SetText(DragText(node));
        item.Set(CatalogDrag.Format, node.Item);
        var data = new DataTransfer();
        data.Add(item);
        _ = DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy);
    }

    /// <summary>Opens the actions of the entry under the pointer, or below the selected row for the keyboard.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Request details.</param>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var byPointer = e.TryGetPosition(_list, out _);
        if (byPointer && (e.Source as Control)?.DataContext is ExplorerNode pointed)
        {
            _list.SelectedItem = pointed;

            // Shortcuts act on the part that had the keyboard last. Without this, they would keep using the page while another source is marked here.
            _ = _list.ContainerFromItem(pointed)?.Focus();
        }

        e.Handled |= OpenMenu(byPointer);
    }

    /// <summary>Opens the actions of the marked entry.</summary>
    /// <param name="byPointer">Whether the menu opens at the pointer, instead of below the row.</param>
    /// <returns>Whether the entry has actions.</returns>
    private bool OpenMenu(bool byPointer)
    {
        if (Selected is not { } node || Commands?.Invoke(node) is not { Count: > 0 } commands)
        {
            return false;
        }

        var menu = new MenuFlyout { ItemsSource = commands };
        if (byPointer || _list.ContainerFromIndex(_list.SelectedIndex) is not { } row)
        {
            menu.ShowAt(_list, true);
        }
        else
        {
            menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
            menu.ShowAt(row);
        }

        return true;
    }
}
