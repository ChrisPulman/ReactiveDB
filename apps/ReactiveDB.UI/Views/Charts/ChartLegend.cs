// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Arranges the names of the series in rows.</summary>
internal static class ChartLegend
{
    /// <summary>Width and height of a color sample.</summary>
    internal const double Swatch = 10;

    /// <summary>Space between a color sample and its name.</summary>
    internal const double Gap = 6;

    /// <summary>Height of a row.</summary>
    internal const double Row = 18;

    /// <summary>Space between two names.</summary>
    private const double Space = 16;

    /// <summary>Largest width of a name.</summary>
    private const double Widest = 180;

    /// <summary>Largest number of rows.</summary>
    private const int MaximumRows = 3;

    /// <summary>Arranges the names.</summary>
    /// <param name="series">Series in the order of their colors.</param>
    /// <param name="area">Available width and the upper left corner.</param>
    /// <returns>Name and place of each entry. Nothing for a single series, whose name is the title of the axis.</returns>
    internal static (string Text, Rect Area)[] Arrange(ChartSeries[] series, in Rect area)
    {
        if (series.Length < 2)
        {
            return [];
        }

        var entries = new List<(string Text, Rect Area)>(series.Length);
        var (x, y) = (area.X, area.Y);
        foreach (var entry in series)
        {
            var text = ChartFont.Fit(entry.Name, Math.Min(Widest, area.Width - Swatch - Gap), ChartFont.Small);
            var width = Swatch + Gap + ChartFont.Measure(text, ChartFont.Small).Width;
            if (x > area.X && x + width > area.Right)
            {
                (x, y) = (area.X, y + Row);
            }

            if (y >= area.Y + (MaximumRows * Row))
            {
                break;
            }

            entries.Add((text, new(x, y, width, Row)));
            x += width + Space;
        }

        return [.. entries];
    }
}
