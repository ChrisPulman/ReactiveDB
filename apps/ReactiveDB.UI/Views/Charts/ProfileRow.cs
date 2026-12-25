// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Creates the lines of a column in a profile.</summary>
internal static class ProfileRow
{
    /// <summary>Width of the small distribution.</summary>
    private const double SparkWidth = 108;

    /// <summary>Height of the small distribution.</summary>
    private const double SparkHeight = 28;

    /// <summary>Width and height of a hint's shape.</summary>
    private const double HintSize = 13;

    /// <summary>Space around a row.</summary>
    private const double Space = 4;

    /// <summary>Creates a row.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>Name, type, facts, first hint and distribution.</returns>
    internal static Control Create(ColumnSummary column)
    {
        var name = Build.Label(column.Name);
        name.FontWeight = FontWeight.SemiBold;
        var type = Build.Label(column.Type, Palette.Muted);
        type.FontSize = ChartFont.Small;
        var title = new DockPanel { HorizontalSpacing = Build.Gap };
        title.Children.Add(Build.Docked(name, Dock.Left));
        title.Children.Add(type);
        var facts = Build.Label(ProfileText.Line(column), Palette.Muted);
        facts.FontSize = ChartFont.Small;
        var lines = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        lines.Children.AddRange([title, facts]);
        if (QualityHint.Find(column) is [var hint, ..])
        {
            lines.Children.Add(Hint(hint));
        }

        var row = new DockPanel { Margin = new(0, Space), HorizontalSpacing = Build.Gap + Build.Gap };
        if (SparkBars.Create(column) is { } spark)
        {
            spark.Width = SparkWidth;
            spark.Height = SparkHeight;
            row.Children.Add(Build.Docked(spark, Dock.Right));
        }

        row.Children.Add(lines);
        return row;
    }

    /// <summary>Creates the line of a hint.</summary>
    /// <param name="hint">Hint.</param>
    /// <returns>Shape and text.</returns>
    internal static DockPanel Hint(QualityHint hint)
    {
        var icon = Build.Icon(hint.IsProblem ? ChartIcons.Warning : Icons.Key, hint.IsProblem ? Palette.Changed : Palette.Muted);
        icon.Width = HintSize;
        icon.Height = HintSize;
        var text = Build.Label(hint.Text);
        text.FontSize = ChartFont.Small;
        var line = new DockPanel { HorizontalSpacing = Space };
        line.Children.Add(Build.Docked(icon, Dock.Left));
        line.Children.Add(text);
        return line;
    }
}
