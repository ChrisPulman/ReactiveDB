// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ReactiveDB.UI.Views.Sources;

/// <summary>Lets the Enter key and a double-click on a list accept the dialog that contains it.</summary>
internal static class ListKeys
{
    /// <summary>Passes the Enter key to the dialog. A list would otherwise use it to select the current row again.</summary>
    /// <param name="list">List.</param>
    /// <param name="owner">Control around the list.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void PassEnter(ListBox list, Control owner) => list.AddHandler(
        InputElement.KeyDownEvent,
        (_, e) =>
        {
            if (e.Key is Key.Enter)
            {
                e.Handled = true;
                Accept(owner, e.KeyModifiers);
            }
        },
        RoutingStrategies.Tunnel);

    /// <summary>Accepts the dialog as the Enter key does.</summary>
    /// <param name="owner">Control in the dialog.</param>
    /// <param name="modifiers">Modifier keys.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Accept(Control owner, KeyModifiers modifiers = KeyModifiers.None) =>
        owner.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, KeyModifiers = modifiers, Source = owner });
}
