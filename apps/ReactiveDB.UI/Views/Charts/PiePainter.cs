// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws a donut and the list of its parts.</summary>
internal static class PiePainter
{
    /// <summary>Space between two slices.</summary>
    private const double Space = 2;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Radius of a color sample.</summary>
    private const double SwatchRadius = 3;

    /// <summary>Size of the total in the middle.</summary>
    private const double TotalSize = 18;

    /// <summary>Space between two columns of the list.</summary>
    private const double Gap = 10;

    /// <summary>Radius below which the middle stays empty.</summary>
    private const double SmallRadius = 36;

    /// <summary>Draws the donut.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="pie">Slices.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, PieShape pie, ChartTheme theme)
    {
        for (var index = 0; index < pie.Points.Length; index++)
        {
            canvas.Polygon(pie.Outline(index), Color(layout, theme, index));
        }

        for (var index = 0; index < pie.Points.Length; index++)
        {
            if (pie.Share(index) is <= 0 or >= 1)
            {
                continue;
            }

            var (from, to) = pie.Border(index);
            canvas.Line(from, to, theme.Surface, Space);
        }

        if (pie.Inner > SmallRadius)
        {
            var total = ChartTicks.Short(pie.Total);
            var size = ChartFont.Measure(total, TotalSize, true);
            canvas.Text(total, new(pie.Center.X - (size.Width * Half), pie.Center.Y - (size.Height * Half)), theme.Text, TotalSize, true);
        }

        List(canvas, layout, pie, theme);
    }

    /// <summary>Returns the color of a part.</summary>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    /// <param name="index">Position.</param>
    /// <returns>The color of a series, or gray for the combined rest.</returns>
    internal static Color Color(ChartLayout layout, ChartTheme theme, int index) =>
        index == GroupChart.MaximumSlices - 1 && layout.Model.X.Categories is { Length: GroupChart.MaximumSlices } names && names[index] == GroupChart.Other ? theme.Axis : theme.Of(index);

    /// <summary>Writes the names, values and shares.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="pie">Slices.</param>
    /// <param name="theme">Colors.</param>
    private static void List(IChartCanvas canvas, ChartLayout layout, PieShape pie, ChartTheme theme)
    {
        var fitting = (int)((pie.List.Height + 1) / PieShape.Row);
        var shown = pie.Points.Length <= fitting ? pie.Points.Length : fitting - 1;
        if (shown < pie.Points.Length && shown >= 0)
        {
            // A short list must not look complete.
            var place = new Point(pie.List.X + ChartLegend.Swatch + ChartLegend.Gap, pie.List.Y + (shown * PieShape.Row) + ((PieShape.Row - ChartFont.Line) * Half));
            canvas.Text($"{pie.Points.Length - shown} more", place, theme.Muted, ChartFont.Small);
        }

        for (var index = 0; index < shown; index++)
        {
            var row = new Rect(pie.List.X, pie.List.Y + (index * PieShape.Row), pie.List.Width, PieShape.Row);
            var share = pie.Share(index).ToString("0.0%", CultureInfo.CurrentCulture);
            var value = ChartTicks.Short(pie.Points[index].Y);
            var (shareWidth, valueWidth) = (ChartFont.Measure(share, ChartFont.Small).Width, ChartFont.Measure(value, ChartFont.Small).Width);
            var top = row.Center.Y - (ChartFont.Line * Half);
            var left = row.X + ChartLegend.Swatch + ChartLegend.Gap;
            canvas.Rectangle(new(row.X, row.Center.Y - (ChartLegend.Swatch * Half), ChartLegend.Swatch, ChartLegend.Swatch), Color(layout, theme, index), SwatchRadius);
            canvas.Text(share, new(row.Right - shareWidth, top), theme.Text, ChartFont.Small);
            var right = row.Right - Math.Max(shareWidth, TotalSize + TotalSize) - Gap - valueWidth;
            canvas.Text(value, new(right, top), theme.Muted, ChartFont.Small);
            canvas.Text(ChartFont.Fit(ChartTicks.Text(layout.Model.X, pie.Points[index].X), Math.Max(0, right - Gap - left), ChartFont.Small), new(left, top), theme.Text, ChartFont.Small);
        }
    }
}
