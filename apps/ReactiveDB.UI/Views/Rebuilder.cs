// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;

namespace ReactiveDB.UI.Views;

/// <summary>Creates the controls of an area again, such as a row of commands, chips or links, without taking them away from the user.</summary>
internal sealed class Rebuilder
{
    /// <summary>Area with the controls.</summary>
    private readonly Control _area;

    /// <summary>Waits while a control is held down.</summary>
    private readonly PressGuard _guard;

    /// <summary>Moves the keyboard when no control of the area accepts it any more, or null.</summary>
    private readonly Action? _leave;

    /// <summary>Initializes a new instance of the <see cref="Rebuilder"/> class.</summary>
    /// <param name="area">Area with the controls.</param>
    /// <param name="leave">Moves the keyboard when no control of the area accepts it any more, or null.</param>
    private Rebuilder(Control area, Action? leave)
    {
        _area = area;
        _leave = leave;
        _guard = PressGuard.Create(area);
    }

    /// <summary>Creates the helper of an area. It lives as long as the area.</summary>
    /// <param name="area">Panel or view whose controls are created again. It stays the same control.</param>
    /// <param name="leave">Moves the keyboard to a suitable place when no control of the area accepts it any more, or null when one always does.</param>
    /// <returns>The helper.</returns>
    internal static Rebuilder Create(Control area, Action? leave = null) => new(area, leave);

    /// <summary>Creates the controls again, now or as soon as the one that is held down is released. The keyboard returns to the control with the same name, or to the nearest one.</summary>
    /// <param name="rebuild">Replaces the controls. It reads the present state when it runs, and can run after the page was closed.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Run(Action rebuild) => _guard.Run(() =>
    {
        var place = NamedPlace.Of(_area);
        rebuild();
        if (place is null)
        {
            return;
        }

        // Controls inside lists exist only after layout.
        _area.UpdateLayout();
        if (!place.Return())
        {
            _leave?.Invoke();
        }
    });
}
