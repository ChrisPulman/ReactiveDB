// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Creates lines of a list with a search.</summary>
internal static class SearchRow
{
    /// <summary>Creates a line with a name and a detail.</summary>
    /// <param name="name">Name.</param>
    /// <param name="detail">Detail at the end of the line.</param>
    /// <param name="isCode">Whether the name is SQL.</param>
    /// <returns>The line.</returns>
    internal static DockPanel Create(string name, string detail, bool isCode = false)
    {
        var label = Build.Label(name);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        if (isCode)
        {
            label.FontFamily = Build.Monospace;
        }

        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        row.Children.AddRange([Build.Docked(Build.Label(detail, Palette.Muted), Dock.Right), label]);
        AutomationProperties.SetName(row, detail.Length == 0 ? name : $"{name}, {detail}");
        return row;
    }
}
