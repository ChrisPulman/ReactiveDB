// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Sources;

/// <summary>Shows one entry of the list of tables that can be combined.</summary>
internal sealed class CombineRow : UserControl
{
    /// <summary>Space before a table, which belongs to the source above it.</summary>
    private static readonly Thickness TableMargin = new(16, 0, 0, 0);

    /// <summary>Shown source or table.</summary>
    private readonly CombineEntry _entry;

    /// <summary>Tells whether a table is selected, or null for a source.</summary>
    private readonly CheckBox? _check;

    /// <summary>Text at the right side.</summary>
    private readonly TextBlock _remark = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Initializes a new instance of the <see cref="CombineRow"/> class.</summary>
    /// <param name="entry">Entry.</param>
    /// <param name="check">Check box of a table, or null for a source.</param>
    private CombineRow(CombineEntry entry, CheckBox? check)
    {
        _entry = entry;
        _check = check;
    }

    /// <summary>Creates a row.</summary>
    /// <param name="entry">Entry.</param>
    /// <returns>The row.</returns>
    internal static CombineRow Create(CombineEntry entry)
    {
        // The row handles the pointer and the keyboard, so that the check box needs neither.
        var check = entry.Item is null ? null : new CheckBox { Focusable = false, IsHitTestVisible = false, MinHeight = 0, Padding = default };
        var row = new CombineRow(entry, check);
        var title = Build.Label(entry.Title);
        title.FontWeight = check is null ? FontWeight.SemiBold : FontWeight.Normal;
        var layout = new Grid { ColumnDefinitions = new("Auto,Auto,*"), ColumnSpacing = Build.Gap, Margin = check is null ? default : TableMargin };
        layout.Children.Add(check ?? (Control)Build.Icon(entry.Source is Data.ProviderSession ? Icons.Server : Icons.Database, Palette.Muted));
        layout.Children.Add(Build.Placed(title, 0, 1));
        layout.Children.Add(Build.Placed(row._remark, 0, Grid.GetColumn(title) + 1));
        row.Content = layout;
        row.Refresh();
        return row;
    }

    /// <summary>Shows the current state of the entry.</summary>
    internal void Refresh()
    {
        _remark.Text = _entry.Note;
        _check?.IsChecked = _entry.IsSelected;
    }
}
