// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views;

/// <summary>Remembers which control has the keyboard. For a row of a list it also remembers the entry, because a list that is filled again uses its rows for other entries.</summary>
internal sealed class FocusPlace
{
    /// <summary>Control with the keyboard.</summary>
    private readonly InputElement _control;

    /// <summary>Row that contains the control, or null outside a list.</summary>
    private readonly ListBoxItem? _row;

    /// <summary>List of the row, or null.</summary>
    private readonly ListBox? _list;

    /// <summary>Entry of the row, or null.</summary>
    private readonly object? _entry;

    /// <summary>Position of the row, or -1.</summary>
    private readonly int _index = -1;

    /// <summary>Initializes a new instance of the <see cref="FocusPlace"/> class.</summary>
    /// <param name="control">Control with the keyboard.</param>
    private FocusPlace(InputElement control)
    {
        _control = control;
        _row = control.FindAncestorOfType<ListBoxItem>(true);
        _list = _row?.FindAncestorOfType<ListBox>();
        if (_list is null)
        {
            return;
        }

        _entry = _list.ItemFromContainer(_row!);
        _index = _list.IndexFromContainer(_row!);
    }

    /// <summary>Remembers the place of the keyboard.</summary>
    /// <param name="visual">Any control of the window.</param>
    /// <returns>The place, or null when nothing has the keyboard.</returns>
    internal static FocusPlace? Of(Visual visual) => FocusFinder.Current(visual) is { } control ? new(control) : null;

    /// <summary>Reports whether the place is inside a control, and disappears with it.</summary>
    /// <param name="root">Control.</param>
    /// <returns>Whether it is the control or one of its descendants.</returns>
    internal bool IsWithin(Visual root) => ReferenceEquals(_control, root) || root.IsVisualAncestorOf(_control);

    /// <summary>Returns the keyboard to the control. When its row shows another entry now, the chosen entry receives it, or the one that has its place.</summary>
    /// <returns>Whether the keyboard moved.</returns>
    internal bool Return()
    {
        if (_list is { ItemCount: > 0, IsEffectivelyVisible: true } list && !Equals(list.ItemFromContainer(_row!), _entry))
        {
            var index = list.SelectedIndex < 0 ? Math.Clamp(_index, 0, list.ItemCount - 1) : list.SelectedIndex;
            list.ScrollIntoView(index);
            list.UpdateLayout();
            return list.ContainerFromIndex(index)?.Focus() is true;
        }

        return _control is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && _control.Focus();
    }
}
