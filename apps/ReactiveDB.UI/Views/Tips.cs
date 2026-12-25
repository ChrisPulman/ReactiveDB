// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Views;

/// <summary>Closes tooltips. A tooltip stays while the pointer rests, also when the keyboard has opened something below it.</summary>
internal static class Tips
{
    /// <summary>Closes the tooltip of the control under the pointer.</summary>
    /// <param name="root">Window, or null.</param>
    internal static void Close(Visual? root)
    {
        for (var visual = root; visual is not null; visual = Pointed(visual))
        {
            if (visual is not Control control || !ToolTip.GetIsOpen(control))
            {
                continue;
            }

            ToolTip.SetIsOpen(control, false);
            return;
        }
    }

    /// <summary>Finds the child under the pointer.</summary>
    /// <param name="visual">Parent.</param>
    /// <returns>The child, or null.</returns>
    private static Visual? Pointed(Visual visual)
    {
        foreach (var child in visual.GetVisualChildren())
        {
            if (child is InputElement { IsPointerOver: true })
            {
                return child;
            }
        }

        return null;
    }
}
