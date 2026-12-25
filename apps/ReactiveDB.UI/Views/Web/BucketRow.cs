// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Web;

/// <summary>Shows one file of a bucket.</summary>
internal sealed class BucketRow : UserControl
{
    /// <summary>Space for the scroll bar, which would cover the size.</summary>
    private const double ScrollSpace = 14;

    /// <summary>Column of the size.</summary>
    private const int SizeColumn = 2;

    /// <summary>Shown file.</summary>
    private readonly BucketFile _file;

    /// <summary>Tells whether the file is downloaded. The list handles the pointer and the keyboard.</summary>
    private readonly CheckBox _check = new() { Focusable = false, IsHitTestVisible = false, MinHeight = 0, Padding = default };

    /// <summary>Initializes a new instance of the <see cref="BucketRow"/> class.</summary>
    /// <param name="file">File.</param>
    private BucketRow(BucketFile file) => _file = file;

    /// <summary>Creates a row.</summary>
    /// <param name="file">File.</param>
    /// <returns>The row.</returns>
    internal static BucketRow Create(BucketFile file)
    {
        var row = new BucketRow(file);
        var name = Build.Label(file.Name);
        ToolTip.SetTip(name, file.Name);
        var layout = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = Build.Gap, Margin = new(0, 0, ScrollSpace, 0) };
        layout.Children.Add(row._check);
        layout.Children.Add(Build.Placed(name, 0, 1));
        layout.Children.Add(Build.Placed(Build.Label(StatusText.Size(file.Length), Palette.Muted), 0, SizeColumn));
        row.Content = layout;
        row.Refresh();
        return row;
    }

    /// <summary>Describes a file for a screen reader.</summary>
    /// <param name="file">File.</param>
    /// <returns>Name, size and state.</returns>
    internal static string Describe(BucketFile file) => $"{file.Name}, {StatusText.Size(file.Length)}, {(file.IsChecked ? "checked" : "not checked")}";

    /// <summary>Shows whether the file is checked now.</summary>
    internal void Refresh() => _check.IsChecked = _file.IsChecked;
}
