// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views;

/// <summary>Entries of a list or a drop-down that is filled again and again. The chosen entry, the keyboard and the visible part stay where the user left them.</summary>
/// <typeparam name="T">Type of the entries.</typeparam>
internal sealed class EntryList<T>
    where T : class
{
    /// <summary>List or drop-down. It has at most one chosen entry.</summary>
    private readonly SelectingItemsControl _list;

    /// <summary>Gets what identifies an entry after the next read.</summary>
    private readonly Func<T, object?> _keyOf;

    /// <summary>Called after the user has chosen another entry.</summary>
    private readonly Action _chosen;

    /// <summary>Called after the list was filled, or null.</summary>
    private readonly Action? _filled;

    /// <summary>Listed entries.</summary>
    private readonly AvaloniaList<T> _entries = [];

    /// <summary>Waits while an entry is held down or the drop-down is open.</summary>
    private readonly PressGuard _guard;

    /// <summary>Entry that was chosen last, also while the list does not have it, or null.</summary>
    private T? _last;

    /// <summary>Last position of this entry.</summary>
    private int _lastIndex;

    /// <summary>Row that had the keyboard before the list became empty, or null.</summary>
    private RowPlace<T>? _left;

    /// <summary>Whether the application changes the list, so that a selection event is not a choice of the user.</summary>
    private bool _isChanging;

    /// <summary>Whether the list returns to what the user sees. A page around it must not scroll to it then.</summary>
    private bool _isSettling;

    /// <summary>Whether the user's choice is reported at present. The list cannot replace its entries before everyone knows it.</summary>
    private bool _isReporting;

    /// <summary>Initializes a new instance of the <see cref="EntryList{T}"/> class.</summary>
    /// <param name="list">List or drop-down.</param>
    /// <param name="keyOf">Gets what identifies an entry after the next read.</param>
    /// <param name="chosen">Called after the user has chosen another entry.</param>
    /// <param name="filled">Called after the list was filled, or null.</param>
    private EntryList(SelectingItemsControl list, Func<T, object?> keyOf, Action chosen, Action? filled)
    {
        _list = list;
        _keyOf = keyOf;
        _chosen = chosen;
        _filled = filled;
        _guard = PressGuard.Create(list);
    }

    /// <summary>Gets the listed entries.</summary>
    internal IReadOnlyList<T> Entries => _entries;

    /// <summary>Gets the chosen entry, or null.</summary>
    internal T? Chosen => _list.SelectedItem as T;

    /// <summary>Gets a value indicating whether the chosen entry no longer exists. Nothing is chosen then, until the entry returns or the user chooses another one.</summary>
    internal bool IsLost => _last is not null && Chosen is null;

    /// <summary>Connects a list. The entries, the selection and its event belong to the result from now on.</summary>
    /// <param name="list">List or drop-down with at most one chosen entry.</param>
    /// <param name="keyOf">
    /// Gets what identifies an entry after the next read, such as its name, or null for an entry that only an equal one replaces, such as a heading.
    /// Keys are compared with <see cref="object.Equals(object, object)"/>.
    /// </param>
    /// <param name="chosen">Called after the user has chosen another entry or none, never while the list is filled.</param>
    /// <param name="filled">Called after every fill, also a late one, or null. It also writes the rows of entries that changed in place, because a row stays with its entry.</param>
    /// <returns>The entries.</returns>
    internal static EntryList<T> Create(SelectingItemsControl list, Func<T, object?> keyOf, Action chosen, Action? filled = null)
    {
        var entries = new EntryList<T>(list, keyOf, chosen, filled);
        list.ItemsSource = entries._entries;
        list.SelectionChanged += (_, e) => entries.OnSelected(e.Source);
        list.AddHandler(Control.RequestBringIntoViewEvent, (_, e) => e.Handled |= entries._isSettling);
        return entries;
    }

    /// <summary>Shows other entries. While the user holds one down or has the drop-down open, and while a choice is reported, they wait.</summary>
    /// <param name="entries">All entries. The list is not changed afterwards.</param>
    /// <param name="whileOpen">Whether they appear in an open drop-down, because it asked for them.</param>
    internal void Fill(IReadOnlyList<T> entries, bool whileOpen = false)
    {
        if (_isReporting)
        {
            _guard.RunLater(() => Show(entries), whileOpen);
            return;
        }

        // Nothing can be chosen in a list without entries.
        if (_entries.Count == 0)
        {
            _guard.RunNow(() => Show(entries));
            return;
        }

        _guard.Run(() => Show(entries), whileOpen);
    }

    /// <summary>Chooses an entry for the user. This is not reported as a choice.</summary>
    /// <param name="index">Position, or -1 for none.</param>
    internal void Select(int index)
    {
        var wasChanging = _isChanging;
        _isChanging = true;
        _list.SelectedIndex = index;
        _isChanging = wasChanging;
        Remember();
    }

    /// <summary>Finds an entry.</summary>
    /// <param name="key">What identifies it, or null.</param>
    /// <returns>Its first position, or -1.</returns>
    internal int IndexOf(object? key)
    {
        for (var index = 0; index < _entries.Count && key is not null; index++)
        {
            if (Equals(_keyOf(_entries[index]), key))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Remembers the choice of the user.</summary>
    /// <param name="source">Control whose selection has changed. It can be a drop-down inside a row.</param>
    private void OnSelected(object? source)
    {
        if (_isChanging || !ReferenceEquals(source, _list))
        {
            return;
        }

        Remember();
        var wasReporting = _isReporting;
        _isReporting = true;
        try
        {
            _chosen();
        }
        finally
        {
            _isReporting = wasReporting;
        }
    }

    /// <summary>Remembers the entry that is chosen now.</summary>
    private void Remember() => (_last, _lastIndex) = (Chosen, _list.SelectedIndex);

    /// <summary>Replaces the entries that differ, and restores what the user sees.</summary>
    /// <param name="entries">All entries.</param>
    private void Show(IReadOnlyList<T> entries)
    {
        var (keyboard, places) = (FindKeyboard(), FindVisible());
        _lastIndex = Chosen is null ? _lastIndex : _list.SelectedIndex;
        _isChanging = true;
        Replace(entries);

        // An entry that has stayed is still chosen.
        if (_list.SelectedIndex < 0)
        {
            _list.SelectedIndex = Find(_last, _lastIndex);
        }

        _isChanging = false;
        if (Chosen is not null)
        {
            Remember();
        }

        _isSettling = true;
        if (_list is ListBox || keyboard is not null)
        {
            // The list scrolls to the chosen entry when it is measured.
            _list.UpdateLayout();
        }

        ShowAgain(places);
        ReturnKeyboard(keyboard);
        _isSettling = false;
        _filled?.Invoke();
    }

    /// <summary>Finds the entry that has replaced an earlier one. Of several entries with the same key it is the equal one, or the nearest one.</summary>
    /// <param name="earlier">Earlier entry, or null.</param>
    /// <param name="place">Its position.</param>
    /// <returns>Position of the present entry, or -1.</returns>
    private int Find(T? earlier, int place)
    {
        var (found, distance, key) = (-1, int.MaxValue, earlier is null ? null : _keyOf(earlier));
        for (var index = 0; index < _entries.Count && earlier is not null; index++)
        {
            var isEqual = Equals(_entries[index], earlier);
            if (!isEqual && (key is null || !Equals(_keyOf(_entries[index]), key)))
            {
                continue;
            }

            // Every equal entry is nearer than all others.
            var steps = Math.Abs(index - place) - (isEqual ? _entries.Count + place : 0);
            (found, distance) = steps < distance ? (index, steps) : (found, distance);
        }

        return found;
    }

    /// <summary>Replaces the entries between the first and the last difference. The rows outside stay the same controls.</summary>
    /// <param name="entries">All entries.</param>
    private void Replace(IReadOnlyList<T> entries)
    {
        var (start, end, shared) = (0, 0, Math.Min(_entries.Count, entries.Count));
        while (start < shared && Equals(_entries[start], entries[start]))
        {
            start++;
        }

        while (end < shared - start && Equals(_entries[^(end + 1)], entries[entries.Count - end - 1]))
        {
            end++;
        }

        var added = new T[entries.Count - start - end];
        for (var index = 0; index < added.Length; index++)
        {
            added[index] = entries[start + index];
        }

        _entries.RemoveRange(start, _entries.Count - start - end);
        _entries.InsertRange(start, added);
    }

    /// <summary>Finds the row that contains the keyboard. A list that became empty has the keyboard for the row that had it before.</summary>
    /// <returns>The row, or null when the keyboard is not in one.</returns>
    private RowPlace<T>? FindKeyboard()
    {
        var focused = FocusFinder.Current(_list);
        if (ReferenceEquals(focused, _list))
        {
            return _left;
        }

        for (var visual = focused as Visual; visual is not null && !ReferenceEquals(visual, _list); visual = visual.GetVisualParent())
        {
            if (visual is Control row && _list.IndexFromContainer(row) is >= 0 and var index)
            {
                return new(_entries[index], index, row, NamedPlace.Of(row));
            }
        }

        return null;
    }

    /// <summary>Gives the keyboard back to the row of the same entry. When it is gone, the row that has its place gets the keyboard, but is not chosen.</summary>
    /// <param name="before">Row before the change, or null.</param>
    private void ReturnKeyboard(RowPlace<T>? before)
    {
        _left = null;
        if (before is null || HasStayed(before))
        {
            // The user can also have left a list without rows.
            _list.ClearValue(InputElement.FocusableProperty);
            return;
        }

        var found = Find(before.Entry, before.Index);
        var index = found < 0 ? Math.Min(before.Index, _entries.Count - 1) : found;

        // A heading does not accept the keyboard.
        if ((FindRow(index, 1) ?? FindRow(index - 1, -1)) is not { } row)
        {
            _left = before;
            _ = (_list.Focusable = true) && _list.Focus();
            return;
        }

        if (before.Place is { } place)
        {
            place.ReturnTo(row);
        }
        else
        {
            _ = row.Focus();
        }

        // A list accepts the keyboard itself only while it has no rows.
        _list.ClearValue(InputElement.FocusableProperty);
    }

    /// <summary>Tells whether the keyboard is still in the row of an entry.</summary>
    /// <param name="before">Row before the change.</param>
    /// <returns>Whether nothing has to be done.</returns>
    private bool HasStayed(RowPlace<T> before) =>
        FocusFinder.IsWithin(before.Row) && _list.IndexFromContainer(before.Row) is >= 0 and var index && Equals(_entries[index], before.Entry);

    /// <summary>Finds the next row that accepts the keyboard.</summary>
    /// <param name="start">First position.</param>
    /// <param name="step">Direction.</param>
    /// <returns>The row, or null.</returns>
    private Control? FindRow(int start, int step)
    {
        for (var index = start; index >= 0 && index < _entries.Count; index += step)
        {
            if (Reach(index) is { } row && FocusFinder.Accepts(row))
            {
                return row;
            }
        }

        return null;
    }

    /// <summary>Gets the row of an entry. A long list creates it only when it is visible.</summary>
    /// <param name="index">Position.</param>
    /// <returns>The row, or null.</returns>
    private Control? Reach(int index)
    {
        if (_list.ContainerFromIndex(index) is { } row)
        {
            return row;
        }

        _list.ScrollIntoView(index);
        _list.UpdateLayout();
        return _list.ContainerFromIndex(index);
    }

    /// <summary>Remembers where rows are on the screen. A list that shows its start continues to show it.</summary>
    /// <returns>Entries, positions and places, the chosen entry first. Null for the start of a list, whose chosen entry is somewhere else.</returns>
    private List<(T Entry, int Index, double Top)>? FindVisible()
    {
        if (_list is not ListBox { Scroll: { } scroll, IsEffectivelyVisible: true })
        {
            return [];
        }

        var places = VisibleRows();
        if (scroll.Offset.Y > 0)
        {
            return places;
        }

        // The list itself keeps the chosen entry visible.
        return places is [var first, ..] && first.Index == _list.SelectedIndex ? [] : null;
    }

    /// <summary>Lists the rows that are visible.</summary>
    /// <returns>Entries, positions and places, the chosen entry first.</returns>
    private List<(T Entry, int Index, double Top)> VisibleRows()
    {
        var places = new List<(T Entry, int Index, double Top)>();
        foreach (var row in _list.GetRealizedContainers())
        {
            var (index, top) = (_list.IndexFromContainer(row), row.TranslatePoint(default, _list)?.Y ?? -row.Bounds.Height);
            if (index >= 0 && IsVisible(top, row.Bounds.Height))
            {
                places.Insert(index == _list.SelectedIndex ? 0 : places.Count, (_entries[index], index, top));
            }
        }

        return places;
    }

    /// <summary>Tells whether a part of a row is visible.</summary>
    /// <param name="top">Place of the row in the list.</param>
    /// <param name="height">Height of the row.</param>
    /// <returns>Whether it is.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsVisible(double top, double height) => top + height > 0 && top < _list.Bounds.Height;

    /// <summary>Scrolls so that a row that was visible has its earlier place on the screen.</summary>
    /// <param name="places">Entries, positions and places before the change, or null for the start of the list.</param>
    private void ShowAgain(List<(T Entry, int Index, double Top)>? places)
    {
        if (places is null)
        {
            _ = (_list as ListBox)?.Scroll?.Offset = default;
            return;
        }

        foreach (var (entry, place, top) in places)
        {
            if (Find(entry, place) is not (>= 0 and var index))
            {
                continue;
            }

            if (Reach(index)?.TranslatePoint(default, _list) is { } now && _list is ListBox { Scroll: { } scroll })
            {
                scroll.Offset = scroll.Offset.WithY(Math.Max(0, scroll.Offset.Y + now.Y - top));
            }

            return;
        }
    }
}
