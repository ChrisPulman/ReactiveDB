// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws the guide line, the selected mark and its values.</summary>
internal static class ChartTooltip
{
    /// <summary>Space inside the box.</summary>
    private const double Padding = 10;

    /// <summary>Space between the mark and the box.</summary>
    private const double Offset = 14;

    /// <summary>Radius of the corners.</summary>
    private const double Radius = 6;

    /// <summary>Largest width of a name.</summary>
    private const double Widest = 200;

    /// <summary>Space between a name and its value.</summary>
    private const double Gap = 16;

    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Opacity of the highlighted group.</summary>
    private const double Highlight = 0.12;

    /// <summary>Thickness of the frame around a selected mark.</summary>
    private const double FrameWidth = 2;

    /// <summary>Draws the selection.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="hit">Selected mark.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartHit hit, ChartTheme theme)
    {
        var area = marks.Area(hit);
        var anchor = Select(canvas, layout, marks, hit, area, theme);
        Box(canvas, layout, hit, anchor, theme);
    }

    /// <summary>Emphasizes the mark.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="hit">Selected mark.</param>
    /// <param name="area">Area of the mark.</param>
    /// <param name="theme">Colors.</param>
    /// <returns>The place that the box belongs to.</returns>
    private static Point Select(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartHit hit, in Rect area, ChartTheme theme)
    {
        var plot = layout.Plot;
        switch (layout.Model.Settings.Kind)
        {
            case ChartKind.Pie:
            {
                canvas.Polyline(marks.Pie.Outline(hit.Index), theme.Text, FrameWidth);
                var (from, to) = marks.Pie.Border(hit.Index);
                return new((from.X + to.X) * Half, (from.Y + to.Y) * Half);
            }

            case ChartKind.Line or ChartKind.Area or ChartKind.Scatter:
            {
                canvas.Line(new(area.X, plot.Y), new(area.X, plot.Bottom), theme.Axis, 1);
                foreach (var (series, place) in Dots(layout, marks, hit))
                {
                    LinePainter.Circle(canvas, place, theme.Of(series), theme.Surface);
                }

                return area.Position;
            }

            default:
            {
                var frame = area.Inflate(1);
                canvas.Rectangle(frame, ChartTheme.Fade(theme.Text, Highlight));
                canvas.Polyline([frame.TopLeft, frame.TopRight, frame.BottomRight, frame.BottomLeft, frame.TopLeft], theme.Text, FrameWidth);
                return new(area.Right, area.Y);
            }
        }
    }

    /// <summary>Finds the dots of all series at the selected place.</summary>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="hit">Selected mark.</param>
    /// <returns>Series and places.</returns>
    private static IEnumerable<(int Series, Point Place)> Dots(ChartLayout layout, ChartMarks marks, ChartHit hit)
    {
        var selected = layout.Model.Series[hit.Series].Points[hit.Index];
        for (var series = 0; series < layout.Model.Series.Length; series++)
        {
            var points = layout.Model.Series[series].Points;
            var index = series == hit.Series ? hit.Index : Array.FindIndex(points, point => point.X >= selected.X);
            if (index >= 0 && points[index] is { IsFilled: true } point && point.X <= selected.X && (series == hit.Series || layout.Model.Settings.Kind is not ChartKind.Scatter))
            {
                yield return (series, marks.Area(new(series, index)).Position);
            }
        }
    }

    /// <summary>Draws the box with the values.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="hit">Selected mark.</param>
    /// <param name="anchor">Place of the mark.</param>
    /// <param name="theme">Colors.</param>
    private static void Box(IChartCanvas canvas, ChartLayout layout, ChartHit hit, Point anchor, ChartTheme theme)
    {
        const double row = ChartLegend.Row;
        var title = ChartFont.Fit(ChartInfo.Place(layout.Model, hit), Widest + Widest, ChartFont.Normal);
        var lines = ChartInfo.Lines(layout.Model, hit);
        const double indent = ChartLegend.Swatch + ChartLegend.Gap;
        var width = ChartFont.Measure(title, ChartFont.Normal, true).Width;
        foreach (var (_, name, value) in lines)
        {
            var text = ChartFont.Measure(ChartFont.Fit(name, Widest, ChartFont.Small), ChartFont.Small).Width;
            width = Math.Max(width, indent + text + Gap + ChartFont.Measure(value, ChartFont.Small, true).Width);
        }

        var size = new Size(width + Padding + Padding, ((lines.Count + 1) * row) + Padding + Padding);
        var box = new Rect(Place(layout, anchor, size), size);
        canvas.Rectangle(box.Inflate(1), theme.Axis, Radius + 1);
        canvas.Rectangle(box, theme.Surface, Radius);
        canvas.Text(title, new(box.X + Padding, box.Y + Padding), theme.Text, ChartFont.Normal, true);
        for (var index = 0; index < lines.Count; index++)
        {
            var (series, name, value) = lines[index];
            var top = box.Y + Padding + ((index + 1) * row);
            if (series >= 0)
            {
                var color = layout.Model.Settings.Kind is ChartKind.Pie ? PiePainter.Color(layout, theme, series) : theme.Of(series);
                canvas.Rectangle(new(box.X + Padding, top + ((ChartFont.Line - ChartLegend.Swatch) * Half), ChartLegend.Swatch, ChartLegend.Swatch), color, Radius * Half);
            }

            canvas.Text(ChartFont.Fit(name, Widest, ChartFont.Small), new(box.X + Padding + indent, top), theme.Muted, ChartFont.Small);
            canvas.Text(value, new(box.Right - Padding - ChartFont.Measure(value, ChartFont.Small, true).Width, top), theme.Text, ChartFont.Small, true);
        }
    }

    /// <summary>Finds a place for the box inside the chart.</summary>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="anchor">Place of the mark.</param>
    /// <param name="size">Size of the box.</param>
    /// <returns>Upper left corner, to the right of the mark when there is space.</returns>
    private static Point Place(ChartLayout layout, Point anchor, Size size)
    {
        var all = layout.Frame.Size;
        var x = anchor.X + Offset + size.Width <= all.Width ? anchor.X + Offset : anchor.X - Offset - size.Width;
        return new(Math.Clamp(x, 1, Math.Max(1, all.Width - size.Width - 1)), Math.Clamp(anchor.Y - (size.Height * Half), 1, Math.Max(1, all.Height - size.Height - 1)));
    }
}
