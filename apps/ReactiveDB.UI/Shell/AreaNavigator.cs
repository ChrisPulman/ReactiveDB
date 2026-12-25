// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Moves the keyboard between the explorer and the areas of the active page.</summary>
internal static class AreaNavigator
{
    /// <summary>Moves to the next or previous area that accepts the keyboard.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="offset">Direction.</param>
    internal static void Step(AppShell shell, int offset)
    {
        var areas = new List<Control>();
        if (shell.Explorer.IsEffectivelyVisible)
        {
            areas.Add(shell.Explorer);
        }

        areas.AddRange(shell.Pages.Current?.Areas ?? [shell.Pages.Start]);

        // An area can contain the next one, as a page contains its results, so the last match is the most exact.
        var current = areas.FindLastIndex(FocusFinder.IsWithin);
        var next = current < 0 && offset < 0 ? 0 : current;
        for (var step = 0; step < areas.Count; step++)
        {
            next = (next + offset + areas.Count) % areas.Count;
            if (Enter(shell, areas[next]))
            {
                return;
            }
        }
    }

    /// <summary>Moves the keyboard to an area.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="area">Area.</param>
    /// <returns>Whether the area accepted the keyboard.</returns>
    private static bool Enter(AppShell shell, Control area)
    {
        if (ReferenceEquals(area, shell.Explorer))
        {
            return shell.Explorer.FocusList();
        }

        if (shell.Pages.Current is { } page && ReferenceEquals(area, page.View))
        {
            page.Focus();
            return FocusFinder.IsWithin(area);
        }

        return FocusFinder.Focus(area);
    }
}
