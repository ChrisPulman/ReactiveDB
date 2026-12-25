// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ReactiveDB.UI.Views;

/// <summary>Lets the keyboard choose in the open list of a box that also accepts typing. The text keeps the keyboard there, so the list itself hears no keys.</summary>
internal static class OpenListKeys
{
    /// <summary>Entries that Page Up and Page Down pass.</summary>
    private const int Page = 10;

    /// <summary>Adds the keys to a box.</summary>
    /// <param name="box">Box that accepts typing.</param>
    /// <returns>The same box.</returns>
    internal static ComboBox Add(ComboBox box)
    {
        box.AddHandler(InputElement.KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        return box;
    }

    /// <summary>Moves through the open list and closes it with Enter.</summary>
    /// <param name="sender">Box.</param>
    /// <param name="e">Key.</param>
    private static void OnKey(object? sender, KeyEventArgs e)
    {
        if (sender is not ComboBox { IsDropDownOpen: true, ItemCount: > 0 } box || e.KeyModifiers is not KeyModifiers.None)
        {
            return;
        }

        if (e.Key is Key.Enter)
        {
            box.IsDropDownOpen = false;
            e.Handled = true;
            return;
        }

        var offset = e.Key switch
        {
            Key.Down => 1,
            Key.Up => -1,
            Key.PageDown => Page,
            Key.PageUp => -Page,
            _ => 0,
        };
        if (offset == 0)
        {
            return;
        }

        box.SelectedIndex = Math.Clamp(box.SelectedIndex + offset, 0, box.ItemCount - 1);
        box.ScrollIntoView(box.SelectedIndex);
        e.Handled = true;
    }
}
