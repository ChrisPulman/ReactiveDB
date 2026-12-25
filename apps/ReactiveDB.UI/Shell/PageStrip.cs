// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Page tabs on one scrolling line, with a list of all pages when they do not fit.</summary>
internal sealed class PageStrip : UserControl
{
    /// <summary>Distance scrolled by one step of the mouse wheel.</summary>
    private const double WheelDistance = 60;

    /// <summary>Distance that turns a press into a drag.</summary>
    private const double DragDistance = 8;

    /// <summary>Center position.</summary>
    private const double Half = 0.5;

    /// <summary>Owner of the pages.</summary>
    private readonly Workspace _pages;

    /// <summary>Builds the context menu of a page.</summary>
    private readonly Func<IPage, IReadOnlyList<Control>> _menu;

    /// <summary>Page tabs. None is selected while the start page is visible beside them.</summary>
    private readonly TabStrip _tabs = new()
    {
        ItemsPanel = new FuncTemplate<Panel?>(static () => new StackPanel { Orientation = Orientation.Horizontal }),
        [ListBox.SelectionModeProperty] = SelectionMode.Single,
    };

    /// <summary>Scrolls the tabs.</summary>
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };

    /// <summary>Opens the list of all pages.</summary>
    private readonly Button _all;

    /// <summary>Ignores a click that was meant for a tab that has just moved, for example because the pages of a source close.</summary>
    private readonly AimGuard _aim;

    /// <summary>Page that the user closes in the strip, or null.</summary>
    private IPage? _closing;

    /// <summary>Whether the tabs are being changed by the application instead of the user.</summary>
    private bool _arranging;

    /// <summary>Pressed tab that can be dragged.</summary>
    private PageTab? _pressed;

    /// <summary>Tab on which the middle button was pressed, or null.</summary>
    private PageTab? _middle;

    /// <summary>Position of the press.</summary>
    private Point _origin;

    /// <summary>Whether the pressed tab is being dragged.</summary>
    private bool _dragging;

    /// <summary>Initializes a new instance of the <see cref="PageStrip"/> class.</summary>
    /// <param name="pages">Owner of the pages.</param>
    /// <param name="menu">Builds the context menu of a page.</param>
    private PageStrip(Workspace pages, Func<IPage, IReadOnlyList<Control>> menu)
    {
        _pages = pages;
        _menu = menu;
        _all = Build.IconAction(Icons.Expanded, "All open pages", ShowAll);

        // The area around the tabs hears of a click before the tabs do.
        _aim = AimGuard.Create(_scroll);
    }

    /// <summary>Gets or sets the time that people need to notice that a tab has moved.</summary>
    internal TimeSpan ReactionTime
    {
        get => _aim.ReactionTime;
        set => _aim.ReactionTime = value;
    }

    /// <summary>Creates the strip.</summary>
    /// <param name="pages">Owner of the pages.</param>
    /// <param name="menu">Builds the context menu of a page.</param>
    /// <returns>The strip.</returns>
    internal static PageStrip Create(Workspace pages, Func<IPage, IReadOnlyList<Control>> menu)
    {
        var strip = new PageStrip(pages, menu);
        strip._scroll.Content = strip._tabs;
        strip._scroll.ScrollChanged += (_, _) => strip.Arrange();
        strip._tabs.SelectionChanged += (_, _) => strip.OnSelected();
        strip._tabs.AddHandler(PointerWheelChangedEvent, strip.OnWheel, RoutingStrategies.Tunnel);
        strip._tabs.AddHandler(PointerPressedEvent, strip.OnPressed, RoutingStrategies.Tunnel);
        strip._tabs.AddHandler(PointerMovedEvent, strip.OnMoved, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        strip._tabs.AddHandler(PointerReleasedEvent, strip.OnReleased, RoutingStrategies.Bubble, true);
        strip._tabs.AddHandler(KeyDownEvent, strip.OnKey, RoutingStrategies.Tunnel);
        strip._tabs.ContextRequested += strip.OnContextRequested;
        AutomationProperties.SetName(strip._tabs, "Open pages");
        strip._all.IsVisible = false;
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(strip._all, Dock.Right));
        layout.Children.Add(strip._scroll);
        strip.Content = layout;
        return strip;
    }

    /// <summary>Adds a tab at the end.</summary>
    /// <param name="page">Page.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(IPage page) => Change(() => _ = _tabs.Items.Add(PageTab.Create(page, Close)));

    /// <summary>Removes a tab.</summary>
    /// <param name="page">Page.</param>
    internal void Remove(IPage page)
    {
        if (Find(page) is not { } tab)
        {
            return;
        }

        // Whoever closes one tab after the other at the same place needs no pause.
        if (!ReferenceEquals(page, _closing) && _tabs.Items.IndexOf(tab) != _tabs.Items.Count - 1)
        {
            _aim.Renew();
        }

        _closing = null;
        Change(() => _ = _tabs.Items.Remove(tab));
        tab.Dispose();
    }

    /// <summary>Marks the active tab and scrolls to it.</summary>
    /// <param name="page">Page, or null.</param>
    internal void Select(IPage? page)
    {
        var tab = page is null ? null : Find(page);
        Change(() => _tabs.SelectedItem = tab);
        if (tab is null)
        {
            return;
        }

        UpdateLayout();
        tab.BringIntoView();
    }

    /// <summary>Moves a tab.</summary>
    /// <param name="from">Current position.</param>
    /// <param name="to">New position.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Move(int from, int to) => Change(() =>
    {
        var selected = _tabs.SelectedItem;
        var tab = _tabs.Items[from];
        _tabs.Items.RemoveAt(from);
        _tabs.Items.Insert(to, tab);
        _tabs.SelectedItem = selected;
    });

    /// <summary>Finds the tab that contains a control.</summary>
    /// <param name="source">Source of an event.</param>
    /// <returns>The tab, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static PageTab? TabOf(object? source) => (source as Visual)?.FindAncestorOfType<PageTab>(true);

    /// <summary>Closes the page of a tab that the user has clicked.</summary>
    /// <param name="page">Page.</param>
    private void Close(IPage page)
    {
        _closing = page;
        _ = _pages.CloseAsync(page);
    }

    /// <summary>Changes the tabs without treating it as a selection by the user.</summary>
    /// <param name="change">Change.</param>
    private void Change(Action change)
    {
        _arranging = true;
        change();
        _arranging = false;
    }

    /// <summary>Finds the tab of a page.</summary>
    /// <param name="page">Page.</param>
    /// <returns>The tab, or null.</returns>
    private PageTab? Find(IPage page)
    {
        foreach (var item in _tabs.Items)
        {
            if (item is PageTab tab && ReferenceEquals(tab.Page, page))
            {
                return tab;
            }
        }

        return null;
    }

    /// <summary>Offers the list of all pages when some tabs are out of sight.</summary>
    private void Arrange() => _all.IsVisible = _scroll.Extent.Width > _scroll.Bounds.Width + (_all.IsVisible ? _all.Bounds.Width : 0) + 1;

    /// <summary>Activates the tab selected by the user. Ctrl and a click on the active tab would leave none selected.</summary>
    private void OnSelected()
    {
        if (_arranging)
        {
            return;
        }

        if (_tabs.SelectedItem is PageTab tab)
        {
            _pages.Activate(tab.Page, false);
        }
        else
        {
            Select(_pages.Current);
        }
    }

    /// <summary>Lists all pages.</summary>
    private void ShowAll()
    {
        var items = new List<Control>();
        foreach (var page in _pages.Items)
        {
            var title = page.Title.Value;
            var text = title.Source.Length == 0 ? title.Text : $"{title.Text}, {title.Source}";
            var item = Build.Command(text.Replace("_", "__", StringComparison.Ordinal), () => _pages.Activate(page));
            item.ToggleType = MenuItemToggleType.Radio;
            item.IsChecked = ReferenceEquals(page, _pages.Current);
            items.Add(item);
        }

        new MenuFlyout { ItemsSource = items, Placement = PlacementMode.BottomEdgeAlignedRight }.ShowAt(_all);
    }

    /// <summary>Scrolls the tabs with a vertical wheel.</summary>
    /// <param name="sender">Tabs.</param>
    /// <param name="e">Wheel details.</param>
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        var distance = (Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y) * WheelDistance;
        var largest = Math.Max(0, _scroll.Extent.Width - _scroll.Viewport.Width);
        _scroll.Offset = _scroll.Offset.WithX(Math.Clamp(_scroll.Offset.X - distance, 0, largest));
        e.Handled = true;
    }

    /// <summary>Remembers a pressed tab.</summary>
    /// <param name="sender">Tabs.</param>
    /// <param name="e">Pointer details.</param>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragging = false;
        var properties = e.GetCurrentPoint(_tabs).Properties;
        _pressed = properties.IsLeftButtonPressed && (e.Source as Visual)?.FindAncestorOfType<Button>(true) is null ? TabOf(e.Source) : null;
        _middle = properties.IsMiddleButtonPressed ? TabOf(e.Source) : null;
        _origin = e.GetPosition(_tabs);
    }

    /// <summary>Moves a dragged tab past its neighbors.</summary>
    /// <param name="sender">Tabs.</param>
    /// <param name="e">Pointer details.</param>
    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } tab)
        {
            return;
        }

        var x = e.GetPosition(_tabs).X;
        if (!_dragging && Math.Abs(x - _origin.X) < DragDistance)
        {
            return;
        }

        // The strip keeps the pointer, because a moved tab leaves the visual tree for a moment.
        _dragging = true;
        e.Pointer.Capture(_tabs);
        var from = _tabs.Items.IndexOf(tab);
        var to = 0;
        while (to < _tabs.Items.Count && !IsPast(to))
        {
            to++;
        }

        if (to == _tabs.Items.Count)
        {
            return;
        }

        _pages.Move(tab.Page, to);
        UpdateLayout();

        bool IsPast(int index)
        {
            if (index == from || _tabs.Items[index] is not PageTab other || x < other.Bounds.Left || x >= other.Bounds.Right)
            {
                return false;
            }

            var center = other.Bounds.Left + (other.Bounds.Width * Half);
            return from < index ? x > center : x < center;
        }
    }

    /// <summary>Ends a drag, closes a tab clicked with the middle button, or moves the keyboard to the page of a clicked tab.</summary>
    /// <param name="sender">Tabs.</param>
    /// <param name="e">Pointer details.</param>
    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var (pressed, middle, dragged) = (_pressed, _middle, _dragging);
        (_pressed, _middle, _dragging) = (null, null, false);
        if (e.InitialPressMouseButton is MouseButton.Middle)
        {
            // The release arrives also after a press that was ignored.
            if (middle is not null && ReferenceEquals(middle, TabOf(e.Source)))
            {
                Close(middle.Page);
                e.Handled = true;
            }
        }
        else if (dragged)
        {
            e.Pointer.Capture(null);
        }
        else if (pressed is not null && ReferenceEquals(pressed, TabOf(e.Source)))
        {
            _pages.Activate(pressed.Page);
        }
    }

    /// <summary>Moves into the page or closes it with the keyboard.</summary>
    /// <param name="sender">Tabs.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || _pages.Current is not { } page)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter or Key.Space or Key.Down:
            {
                _pages.Activate(page);
                break;
            }

            case var key when Gestures.IsDelete(key):
            {
                _ = _pages.CloseAsync(page);
                break;
            }

            default:
            {
                return;
            }
        }

        e.Handled = true;
    }

    /// <summary>Opens the actions of a tab.</summary>
    /// <param name="sender">Tabs.</param>
    /// <param name="e">Request details.</param>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (TabOf(e.Source) is not { } tab)
        {
            return;
        }

        var menu = new MenuFlyout { ItemsSource = _menu(tab.Page), Placement = PlacementMode.BottomEdgeAlignedLeft };
        menu.ShowAt(tab, e.TryGetPosition(tab, out _));
        e.Handled = true;
    }
}
