// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Lists every shortcut.</summary>
internal static class ShortcutTable
{
    /// <summary>Space between the columns.</summary>
    private const double ColumnGap = 18;

    /// <summary>Space between lines.</summary>
    private const double LineGap = 4;

    /// <summary>Space above a heading.</summary>
    private const double HeadingGap = 10;

    /// <summary>Shows the list until it is closed.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>Completion when the list is closed.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ShowAsync(AppShell shell) =>
        shell.Dialogs.ShowAsync("Keyboard shortcuts", Create(shell.Commands.Shortcuts()), null, null, new DialogOptions { StartsOnClose = true });

    /// <summary>Creates the list.</summary>
    /// <param name="shortcuts">Shortcuts ordered by group.</param>
    /// <returns>The list.</returns>
    private static Grid Create(List<Shortcut> shortcuts)
    {
        var grid = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = ColumnGap, RowSpacing = LineGap };
        CommandGroup? group = null;
        foreach (var shortcut in shortcuts)
        {
            if (shortcut.Group != group)
            {
                var heading = Build.Label(CommandGroups.Name(shortcut.Group));
                heading.FontWeight = Avalonia.Media.FontWeight.SemiBold;
                heading.Margin = new(0, group is null ? 0 : HeadingGap, 0, 0);
                Avalonia.Automation.AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel);
                Grid.SetColumnSpan(heading, grid.ColumnDefinitions.Count);
                AddLine(heading);
                group = shortcut.Group;
            }

            AddLine(Build.Label(shortcut.Keys, Palette.Muted), Build.Text(shortcut.Text));
        }

        return grid;

        void AddLine(Control left, Control? right = null)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new(GridLength.Auto));
            grid.Children.Add(Build.Placed(left, row, 0));
            if (right is not null)
            {
                grid.Children.Add(Build.Placed(right, row, 1));
            }
        }
    }
}
