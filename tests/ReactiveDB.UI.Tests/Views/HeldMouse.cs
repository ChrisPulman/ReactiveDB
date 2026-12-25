// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>A mouse button that is held down on a control, so that a check changes the window between press and release.</summary>
internal sealed class HeldMouse
{
    /// <summary>Window of the control.</summary>
    private readonly TopLevel _window;

    /// <summary>Place of the pointer.</summary>
    private readonly Point _point;

    /// <summary>Initializes a new instance of the <see cref="HeldMouse"/> class.</summary>
    /// <param name="window">Window of the control.</param>
    /// <param name="point">Place of the pointer.</param>
    private HeldMouse(TopLevel window, Point point) => (_window, _point) = (window, point);

    /// <summary>Presses the mouse button on the center of a control.</summary>
    /// <param name="control">Visible control.</param>
    /// <returns>The held button.</returns>
    internal static HeldMouse Press(Control control)
    {
        Interface.Draw();
        var window = TopLevel.GetTopLevel(control)!;
        var held = new HeldMouse(window, control.TranslatePoint(new Rect(control.Bounds.Size).Center, window)!.Value);
        window.MouseDown(held._point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        return held;
    }

    /// <summary>Releases the mouse button at the same place.</summary>
    internal void Release()
    {
        _window.MouseUp(_point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
