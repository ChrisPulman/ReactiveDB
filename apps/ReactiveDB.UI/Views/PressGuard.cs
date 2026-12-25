// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views;

/// <summary>Leaves the controls in an area alone while one of them is held down with the mouse or the space bar, or has an open list. A replaced control would never get the release.</summary>
internal sealed class PressGuard
{
    /// <summary>Area with the controls.</summary>
    private readonly Control _area;

    /// <summary>Pointer that was pressed last in the area, or null.</summary>
    private IPointer? _pointer;

    /// <summary>Open list that the change waits for, or null.</summary>
    private ComboBox? _open;

    /// <summary>Latest change that waits, or null.</summary>
    private WaitingChange? _waiting;

    /// <summary>Initializes a new instance of the <see cref="PressGuard"/> class.</summary>
    /// <param name="area">Area with the controls.</param>
    private PressGuard(Control area) => _area = area;

    /// <summary>Gets a value indicating whether the user is in the middle of a click or a choice in the area.</summary>
    internal bool IsHeld => IsPressed() || FindOpenList() is not null;

    /// <summary>Creates the guard of an area. It lives as long as the area.</summary>
    /// <param name="area">Control whose content is created again now and then, such as a row of buttons, a list or a drop-down.</param>
    /// <returns>The guard.</returns>
    internal static PressGuard Create(Control area)
    {
        var guard = new PressGuard(area);
        area.AddHandler(InputElement.PointerPressedEvent, (_, e) => guard._pointer = e.Pointer, RoutingStrategies.Tunnel, true);
        area.AddHandler(InputElement.KeyUpEvent, (_, _) => guard.Continue(), RoutingStrategies.Bubble, true);
        area.AddHandler(InputElement.LostFocusEvent, (_, _) => guard.Continue(), RoutingStrategies.Bubble, true);

        // Every way to end a press releases the pointer, also one outside the area. An open list is a window of its own and tells only the release.
        area.PointerCaptureLost += (_, _) => guard.Continue();
        area.AddHandler(InputElement.PointerReleasedEvent, (_, _) => guard.Continue(), RoutingStrategies.Bubble, true);
        return guard;
    }

    /// <summary>Makes a change now, or as soon as the user has let go. Of several changes that wait, only the latest one is made.</summary>
    /// <param name="change">Change of the controls. It can run after the page was closed.</param>
    /// <param name="whileOpen">Whether it does not wait for an open list, because it is meant for that list.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Run(Action change, bool whileOpen = false) => Run(new(change, whileOpen, ExecutionContext.Capture()));

    /// <summary>Makes a change at once, also while the user holds something down. No change waits any more.</summary>
    /// <param name="change">Change of the controls.</param>
    internal void RunNow(Action change)
    {
        _waiting = null;
        change();
    }

    /// <summary>Makes a change after the present event, or later when the user holds something down then.</summary>
    /// <param name="change">Change of the controls.</param>
    /// <param name="whileOpen">Whether it does not wait for an open list, because it is meant for that list.</param>
    internal void RunLater(Action change, bool whileOpen = false)
    {
        _waiting = new(change, whileOpen, ExecutionContext.Capture());
        Continue();
    }

    /// <summary>Makes a change now, or as soon as the user has let go.</summary>
    /// <param name="change">Change.</param>
    private void Run(WaitingChange change)
    {
        var open = FindOpenList();
        if (IsPressed() || (open is not null && !change.WhileOpen))
        {
            _waiting = change;
            Watch(open);
            return;
        }

        _waiting = null;
        change.Run();
    }

    /// <summary>Tells whether the mouse button or the space bar is held down on a control of the area.</summary>
    /// <returns>Whether a release will follow.</returns>
    private bool IsPressed() =>
        (_pointer?.Captured is Visual pressed && Contains(pressed))
        || (FocusFinder.Current(_area) is Button { IsPressed: true } button && Contains(button));

    /// <summary>Tells whether a control is a part of the area or of an open list in it.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Whether it is.</returns>
    private bool Contains(Visual control)
    {
        foreach (var visual in control.GetSelfAndVisualAncestors())
        {
            if (ReferenceEquals(visual, _area) || _area.IsLogicalAncestorOf(visual))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the open list in which the keyboard is.</summary>
    /// <returns>The drop-down, or null.</returns>
    private ComboBox? FindOpenList()
    {
        if (FocusFinder.Current(_area) is not { } focused || !FocusFinder.IsWithin(_area))
        {
            return null;
        }

        for (ILogical? element = focused; element is not null && !ReferenceEquals(element, _area.GetLogicalParent()); element = element.GetLogicalParent())
        {
            if (element is ComboBox { IsDropDownOpen: true } box)
            {
                return box;
            }
        }

        return null;
    }

    /// <summary>Notices when an open list closes.</summary>
    /// <param name="box">Open drop-down, or null.</param>
    private void Watch(ComboBox? box)
    {
        _open?.DropDownClosed -= OnClosed;
        _open = box;
        _open?.DropDownClosed += OnClosed;
    }

    /// <summary>Continues after an open list was closed.</summary>
    /// <param name="sender">Drop-down.</param>
    /// <param name="e">Not used.</param>
    private void OnClosed(object? sender, EventArgs e)
    {
        Watch(null);
        Continue();
    }

    /// <summary>Makes the change that waits after the release has done its work.</summary>
    private void Continue()
    {
        if (_waiting is not null)
        {
            Dispatcher.UIThread.Post(RunWaiting, DispatcherPriority.Input);
        }
    }

    /// <summary>Makes the change that waits, unless the user has pressed something again.</summary>
    private void RunWaiting()
    {
        if (_waiting is { } change)
        {
            Run(change);
        }
    }
}
