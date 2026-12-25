// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Finds an item by its text and opens it, with the mouse or while the keyboard stays in the search.</summary>
internal sealed class SearchList : UserControl
{
    /// <summary>Finds the items that match the searched text, best matches first.</summary>
    private readonly Func<string, IReadOnlyList<object>> _find;

    /// <summary>Called with the chosen item.</summary>
    private readonly Action<object> _choose;

    /// <summary>Searched text.</summary>
    private readonly TextBox _search = new();

    /// <summary>List of the items that match, drawn only while they are visible.</summary>
    private readonly ListBox _list = new() { Background = Avalonia.Media.Brushes.Transparent };

    /// <summary>Gets what identifies an item.</summary>
    private readonly Func<object, object> _keyOf;

    /// <summary>Items that match. The selected one and the keyboard stay when they are found again.</summary>
    private readonly EntryList<object> _items;

    /// <summary>Explains an empty list.</summary>
    private readonly TextBlock _empty = Build.Text("Nothing matches. Try fewer or other words.", Palette.Muted);

    /// <summary>Initializes a new instance of the <see cref="SearchList"/> class.</summary>
    /// <param name="keyOf">Gets what identifies an item.</param>
    /// <param name="find">Finds the items that match the searched text.</param>
    /// <param name="choose">Called with the chosen item.</param>
    private SearchList(Func<object, object> keyOf, Func<string, IReadOnlyList<object>> find, Action<object> choose)
    {
        _keyOf = keyOf;
        _find = find;
        _choose = choose;
        _items = EntryList<object>.Create(_list, keyOf, static () => { }, OnFilled);
    }

    /// <summary>Gets the selected item, or null.</summary>
    internal object? Selected => _items.Chosen;

    /// <summary>Creates the list.</summary>
    /// <param name="hint">Text of the empty search.</param>
    /// <param name="name">Name of the list.</param>
    /// <param name="keyOf">Gets what identifies an item when the items are found again.</param>
    /// <param name="row">Creates the row of an item.</param>
    /// <param name="find">Finds the items that match the searched text, best matches first.</param>
    /// <param name="choose">Called with the chosen item.</param>
    /// <returns>The control.</returns>
    internal static SearchList Create(
        string hint,
        string name,
        Func<object, object> keyOf,
        Func<object, Control> row,
        Func<string, IReadOnlyList<object>> find,
        Action<object> choose)
    {
        var view = new SearchList(keyOf, find, choose);
        view._search.PlaceholderText = hint;
        view._list.Classes.Add(AppStyles.Dense);
        view._list.ItemTemplate = new FuncDataTemplate<object>((item, _) => item is null ? new Panel() : row(item));
        view._list.AddHandler(KeyDownEvent, view.OnListKey, RoutingStrategies.Tunnel);
        view._list.AddHandler(TappedEvent, view.OnTapped, RoutingStrategies.Bubble);
        view._search.TextChanged += (_, _) => view.ShowBest();
        view._search.KeyDown += view.OnSearchKey;
        AutomationProperties.SetName(view._search, hint);
        AutomationProperties.SetName(view._list, name);
        view.ShowBest();
        var layout = new DockPanel { VerticalSpacing = Build.Gap };
        layout.Children.AddRange([Build.Docked(view._search, Dock.Top), Build.Docked(view._empty, Dock.Top), view._list]);
        view.Content = layout;
        return view;
    }

    /// <summary>Moves the keyboard to the search.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void FocusSearch() => _ = _search.Focus();

    /// <summary>Forgets the searched text and finds every item again.</summary>
    internal void Restart()
    {
        _search.Clear();
        ShowBest();
    }

    /// <summary>Finds the items again after they have changed. The selected one stays selected, and no other one replaces it when it is gone.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Refresh() => _items.Fill(_find(_search.Text ?? string.Empty));

    /// <summary>Goes on to the next item before the user removes the selected one, so that several can be removed one after another.</summary>
    /// <param name="key">What identifies the removed item.</param>
    internal void Leave(object key)
    {
        if (Selected is not { } selected || !_keyOf(selected).Equals(key))
        {
            return;
        }

        var place = _list.SelectedIndex;
        _items.Select(place + 1 < _items.Entries.Count ? place + 1 : place - 1);
    }

    /// <summary>Shows the items that match the searched text, and selects the best one.</summary>
    private void ShowBest()
    {
        Refresh();
        _items.Select(_items.Entries.Count == 0 ? -1 : 0);
    }

    /// <summary>Explains an empty list, and selects the first item of a list that had none.</summary>
    private void OnFilled()
    {
        var count = _items.Entries.Count;
        _empty.IsVisible = count == 0 && !string.IsNullOrWhiteSpace(_search.Text);
        if (count != 0 && Selected is null && !_items.IsLost)
        {
            _items.Select(0);
        }
    }

    /// <summary>Chooses the selected item.</summary>
    private void Choose()
    {
        if (_list.SelectedItem is { } item)
        {
            _choose(item);
        }
    }

    /// <summary>Chooses the clicked item, unless a button within the row was clicked.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Pointer details.</param>
    private void OnTapped(object? sender, TappedEventArgs e)
    {
        var source = e.Source as Visual;
        if (source?.FindAncestorOfType<Button>(true) is null && source?.FindAncestorOfType<ListBoxItem>(true) is not null)
        {
            Choose();
        }
    }

    /// <summary>Chooses with Enter.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space) || (e.Source as Visual)?.FindAncestorOfType<Button>(true) is not null)
        {
            return;
        }

        e.Handled = true;
        Choose();
    }

    /// <summary>Moves through the list while the keyboard stays in the search.</summary>
    /// <param name="sender">Search.</param>
    /// <param name="e">Key details.</param>
    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
            {
                Choose();
                break;
            }

            case Key.Escape when !string.IsNullOrEmpty(_search.Text):
            {
                _search.Clear();
                break;
            }

            case Key.Down or Key.Up:
            {
                _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + (e.Key is Key.Down ? 1 : -1), Math.Min(0, _list.ItemCount - 1), _list.ItemCount - 1);
                _list.ScrollIntoView(_list.SelectedIndex);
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
