// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Notices that somebody uses the application, so that nothing interrupts them.</summary>
internal static class Presence
{
    /// <summary>Watches the keys and the pointer.</summary>
    /// <param name="view">View with everything that the user can touch.</param>
    internal static void Watch(Interactive view)
    {
        view.AddHandler(InputElement.KeyDownEvent, OnUsed, RoutingStrategies.Tunnel, true);
        view.AddHandler(InputElement.PointerMovedEvent, OnUsed, RoutingStrategies.Tunnel, true);
        view.AddHandler(InputElement.PointerPressedEvent, OnUsed, RoutingStrategies.Tunnel, true);
        view.AddHandler(InputElement.PointerWheelChangedEvent, OnUsed, RoutingStrategies.Tunnel, true);
    }

    /// <summary>Notes the time.</summary>
    /// <param name="sender">View.</param>
    /// <param name="e">Key or movement.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void OnUsed(object? sender, RoutedEventArgs e) => MemoryTrim.Shared.Touch();
}
