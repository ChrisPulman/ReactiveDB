// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;

namespace ReactiveDB.UI.Shell;

/// <summary>Arranges the commands of a menu: one below the other in a short menu, and with a submenu for each large group in a long one.</summary>
internal static class MenuLayout
{
    /// <summary>Most commands of a menu without submenus.</summary>
    internal const int LongestFlat = 14;

    /// <summary>Fewest commands that are worth a submenu.</summary>
    private const int SmallestSubmenu = 3;

    /// <summary>Arranges commands.</summary>
    /// <param name="entries">Commands in the order of their groups, with their menu items.</param>
    /// <returns>Menu items with separators between groups.</returns>
    internal static List<Control> Arrange(List<(AppCommand Command, MenuItem Item)> entries)
    {
        var items = new List<Control>();
        var followsSubmenu = false;
        for (var start = 0; start < entries.Count;)
        {
            var end = start;
            var others = 0;
            for (; end < entries.Count && entries[end].Command.Group == entries[start].Command.Group; end++)
            {
                others += entries[end].Command.IsMain ? 0 : 1;
            }

            var isFolded = entries.Count > LongestFlat && others >= SmallestSubmenu;
            if (items.Count != 0 && !(followsSubmenu && isFolded && others == end - start))
            {
                items.Add(new Separator());
            }

            Append(items, entries.GetRange(start, end - start), isFolded);
            followsSubmenu = isFolded;
            start = end;
        }

        return items;
    }

    /// <summary>Appends one group.</summary>
    /// <param name="items">Menu.</param>
    /// <param name="group">Commands of the group.</param>
    /// <param name="isFolded">Whether the commands that are used less often move into a submenu.</param>
    private static void Append(List<Control> items, List<(AppCommand Command, MenuItem Item)> group, bool isFolded)
    {
        var others = new List<Control>();
        foreach (var (command, item) in group)
        {
            (isFolded && !command.IsMain ? others : items).Add(item);
        }

        if (others.Count != 0)
        {
            items.Add(new MenuItem { Header = CommandGroups.Name(group[0].Command.Group), ItemsSource = others });
        }
    }
}
