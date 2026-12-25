// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views;

/// <summary>Names the shortcuts in menus like the command search does: "Alt+Enter" instead of "Alt+Return". Menus on macOS keep the signs of the system.</summary>
internal static class MenuKeys
{
    /// <summary>Text of the shortcut in the template of a menu entry.</summary>
    private const string TextPart = "PART_InputGestureText";

    /// <summary>Starts to name the shortcuts of every menu.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Register() => _ = TemplatedControl.TemplateAppliedEvent.AddClassHandler<MenuItem>(Name);

    /// <summary>Names the shortcut of a menu entry.</summary>
    /// <param name="item">Menu entry.</param>
    /// <param name="e">Parts of the template.</param>
    private static void Name(MenuItem item, TemplateAppliedEventArgs e)
    {
        if (item.InputGesture is { } gesture && e.NameScope.Find<TextBlock>(TextPart) is { } text)
        {
            text.Text = OperatingSystem.IsMacOS() ? Gestures.ForMac(gesture).ToString("p", null) : Gestures.Text(gesture);
        }
    }
}
