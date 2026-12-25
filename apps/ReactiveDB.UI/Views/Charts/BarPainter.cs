// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws bars and histograms.</summary>
internal static class BarPainter
{
    /// <summary>Radius of the end of a bar.</summary>
    private const double Radius = 4;

    /// <summary>Lines that form one round corner.</summary>
    private const int Corner = 4;

    /// <summary>Largest number of bars with a written value.</summary>
    private const int MaximumLabels = 14;

    /// <summary>Space between a bar and its value.</summary>
    private const double Gap = 4;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Draws the bars.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartTheme theme)
    {
        var model = layout.Model;
        for (var series = 0; series < model.Series.Length; series++)
        {
            var points = model.Series[series].Points;
            for (var index = 0; index < points.Length; index++)
            {
                if (!points[index].IsFilled)
                {
                    continue;
                }

                Bar(canvas, layout, marks.Area(new(series, index)), points[index].Y, theme.Of(series));
            }
        }

        if (model.Series is not [{ Points.Length: <= MaximumLabels } only] || model.Settings.Kind is ChartKind.Histogram)
        {
            return;
        }

        Labels(canvas, layout, marks, only.Points, theme.Text);
    }

    /// <summary>Writes the values at the ends of the bars when there is space for all of them.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Areas of the bars.</param>
    /// <param name="points">Values.</param>
    /// <param name="color">Text color.</param>
    private static void Labels(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartPoint[] points, Color color)
    {
        var labels = new List<(string Text, Point Place)>();
        for (var index = 0; index < points.Length; index++)
        {
            if (!points[index].IsFilled)
            {
                continue;
            }

            var text = ChartTicks.Short(points[index].Y);
            if (Place(layout, marks.Area(new(0, index)), points[index].Y, text) is not { } place)
            {
                return;
            }

            labels.Add((text, place));
        }

        foreach (var (text, place) in labels)
        {
            canvas.Text(text, place, color, ChartFont.Small);
        }
    }

    /// <summary>Draws one bar with a round end at its value.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="area">Area of the bar.</param>
    /// <param name="value">Value.</param>
    /// <param name="color">Color.</param>
    private static void Bar(IChartCanvas canvas, ChartLayout layout, in Rect area, double value, Color color)
    {
        var isHorizontal = layout.IsHorizontal;
        var length = isHorizontal ? area.Width : area.Height;
        var width = isHorizontal ? area.Height : area.Width;
        if (layout.Model.Settings.IsStacked)
        {
            // The space between the parts of a stack belongs to the parts, so that the total stays exact.
            var gap = length > Gap ? 1 : 0;
            canvas.Rectangle(isHorizontal ? area.Deflate(new Thickness(gap, 0, 0, 0)) : area.Deflate(new Thickness(0, 0, 0, gap)), color);
            return;
        }

        if (length <= Radius + Radius || width <= Radius + Radius)
        {
            canvas.Rectangle(area, color);
            return;
        }

        canvas.Polygon(Round(area, isHorizontal, value < 0), color);
    }

    /// <summary>Creates the outline of a bar with round corners at its value.</summary>
    /// <param name="area">Area of the bar.</param>
    /// <param name="isHorizontal">Whether the bar grows to the side.</param>
    /// <param name="isNegative">Whether the value is below zero.</param>
    /// <returns>Corners that start and end at the line of zero.</returns>
    private static List<Point> Round(in Rect area, bool isHorizontal, bool isNegative)
    {
        var (left, top, right, bottom) = (area.X, area.Y, area.Right, area.Bottom);
        var (length, width) = isHorizontal ? (area.Width, area.Height) : (area.Height, area.Width);
        var outline = new List<Point>();
        for (var step = 0; step <= Corner + Corner + 1; step++)
        {
            var isFirst = step <= Corner;
            var (sine, cosine) = Math.SinCos((isFirst ? step : step - 1) * Math.PI * Half / Corner);
            var along = length - Radius + (sine * Radius);
            var across = isFirst ? Radius - (cosine * Radius) : width - Radius - (cosine * Radius);
            outline.Add(Turn(along, across));
        }

        outline.Add(Turn(0, width));
        outline.Insert(0, Turn(0, 0));
        return outline;

        Point Turn(double along, double across) => (isHorizontal, isNegative) switch
        {
            (true, true) => new(right - along, top + across),
            (true, false) => new(left + along, top + across),
            (false, true) => new(left + across, top + along),
            _ => new(left + across, bottom - along),
        };
    }

    /// <summary>Finds the place of a value at the end of its bar.</summary>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="area">Area of the bar.</param>
    /// <param name="value">Value.</param>
    /// <param name="text">Written value.</param>
    /// <returns>The upper left corner, or null when there is no space.</returns>
    private static Point? Place(ChartLayout layout, in Rect area, double value, string text)
    {
        var size = ChartFont.Measure(text, ChartFont.Small);
        var top = value < 0 ? area.Bottom + Gap : area.Y - Gap - size.Height;
        var left = value < 0 ? area.X - Gap - size.Width : area.Right + Gap;
        var label = layout.IsHorizontal
            ? new Rect(new(left, area.Center.Y - (size.Height * Half)), size)
            : new Rect(new(area.Center.X - (size.Width * Half), top), size);
        var isFree = layout.IsHorizontal
            ? label.X >= layout.Plot.X && label.Right <= layout.Plot.Right
            : size.Width + Gap <= layout.Plot.Width / layout.Horizontal.Axis.Length && top >= layout.Plot.Y && label.Bottom <= layout.Plot.Bottom;
        return isFree ? label.Position : null;
    }
}
