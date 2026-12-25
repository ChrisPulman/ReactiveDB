// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Shell;

/// <summary>Remembers the position of splitters between two panels that share the space.</summary>
internal static class SplitMemory
{
    /// <summary>Smallest remembered share, which keeps both panels visible.</summary>
    private const double SmallestShare = 0.05;

    /// <summary>Restores a splitter and stores its position after every change by the user.</summary>
    /// <param name="grid">Grid that contains the splitter between the two panels.</param>
    /// <param name="splitter">Splitter in a row or column of its own.</param>
    /// <param name="name">Name of the position. Views with the same name share it.</param>
    /// <param name="label">Accessible name, such as "Height of the editor".</param>
    /// <param name="settings">Preferences.</param>
    internal static void Follow(Grid grid, GridSplitter splitter, string name, string label, SettingsStore settings)
    {
        var rows = splitter.ResizeDirection is GridResizeDirection.Rows;
        var index = rows ? Grid.GetRow(splitter) : Grid.GetColumn(splitter);
        AutomationProperties.SetName(splitter, label);
        if (settings.State.Value.Window.Splits?.TryGetValue(name, out var share) is true && share is >= SmallestShare and <= 1 - SmallestShare)
        {
            Apply(grid, rows, index, share);
        }

        splitter.DragCompleted += (_, _) => Store();
        splitter.KeyUp += (_, e) =>
        {
            if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                Store();
            }
        };

        void Store()
        {
            var first = rows ? grid.RowDefinitions[index - 1].ActualHeight : grid.ColumnDefinitions[index - 1].ActualWidth;
            var second = rows ? grid.RowDefinitions[index + 1].ActualHeight : grid.ColumnDefinitions[index + 1].ActualWidth;
            if (first + second > 0)
            {
                settings.Update(current => current with { Layout = current.Window.WithSplit(name, Math.Clamp(first / (first + second), SmallestShare, 1 - SmallestShare)) });
            }
        }
    }

    /// <summary>Divides the space.</summary>
    /// <param name="grid">Grid.</param>
    /// <param name="rows">Whether the panels are above each other.</param>
    /// <param name="index">Position of the splitter.</param>
    /// <param name="share">Share of the first panel.</param>
    private static void Apply(Grid grid, bool rows, int index, double share)
    {
        var first = new GridLength(share, GridUnitType.Star);
        var second = new GridLength(1 - share, GridUnitType.Star);
        if (rows)
        {
            (grid.RowDefinitions[index - 1].Height, grid.RowDefinitions[index + 1].Height) = (first, second);
        }
        else
        {
            (grid.ColumnDefinitions[index - 1].Width, grid.ColumnDefinitions[index + 1].Width) = (first, second);
        }
    }
}
