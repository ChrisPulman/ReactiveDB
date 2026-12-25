// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws a complete chart.</summary>
internal static class ChartPainter
{
    /// <summary>One half of a length.</summary>
    private const double Half = 0.5;

    /// <summary>Radius of a color sample.</summary>
    private const double SwatchRadius = 3;

    /// <summary>Space around the marks for a dot on the edge.</summary>
    private const double Edge = 6;

    /// <summary>Size of a title.</summary>
    private const double TitleSize = 14;

    /// <summary>Draws a chart.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        canvas.Rectangle(new(layout.Frame.Size), theme.Surface);
        if (layout.Frame.Title is { } title)
        {
            canvas.Text(ChartFont.Fit(title, layout.Frame.Size.Width - (layout.TitlePlace.X / Half), TitleSize), layout.TitlePlace, theme.Text, TitleSize, true);
        }

        for (var series = 0; series < layout.Legend.Length; series++)
        {
            var (text, area) = layout.Legend[series];
            canvas.Rectangle(new(area.X, area.Y + ((area.Height - ChartLegend.Swatch) * Half), ChartLegend.Swatch, ChartLegend.Swatch), theme.Of(series), SwatchRadius);
            canvas.Text(text, new(area.X + ChartLegend.Swatch + ChartLegend.Gap, area.Center.Y - (ChartFont.Line * Half)), theme.Text, ChartFont.Small);
        }

        var marks = new ChartMarks(layout);
        if (layout.Model.Settings.Kind is ChartKind.Pie)
        {
            PiePainter.Paint(canvas, layout, marks.Pie, theme);
            return;
        }

        Grid(canvas, layout, theme);

        // Dots on the edge of a complete chart stay whole.
        var free = layout.Frame.Range is null ? Edge : 0;
        using (canvas.Clip(layout.Plot.Inflate(new Thickness(free, Edge))))
        {
            Marks(canvas, layout, marks, theme);
        }

        Labels(canvas, layout, theme);
        if (layout.Model.Settings.Kind is ChartKind.HeatMap)
        {
            HeatPainter.Scale(canvas, layout, theme);
        }
    }

    /// <summary>Draws the marks.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="theme">Colors.</param>
    private static void Marks(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartTheme theme)
    {
        switch (layout.Model.Settings.Kind)
        {
            case ChartKind.Line or ChartKind.Area:
            {
                LinePainter.Paint(canvas, layout, theme);
                break;
            }

            case ChartKind.Scatter:
            {
                LinePainter.Dots(canvas, layout, theme);
                break;
            }

            case ChartKind.HeatMap:
            {
                HeatPainter.Paint(canvas, layout, marks, theme);
                break;
            }

            case ChartKind.BoxPlot:
            {
                BoxPainter.Paint(canvas, layout, marks, theme);
                break;
            }

            default:
            {
                BarPainter.Paint(canvas, layout, marks, theme);
                break;
            }
        }
    }

    /// <summary>Draws the lines behind the marks and the line of the value zero.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    private static void Grid(IChartCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        var (plot, kind) = (layout.Plot, layout.Model.Settings.Kind);
        if (kind is ChartKind.HeatMap)
        {
            return;
        }

        if (layout.IsHorizontal || kind is ChartKind.Scatter)
        {
            foreach (var tick in layout.Horizontal.Ticks)
            {
                var x = Crisp(layout.X(tick.Value));
                canvas.Line(new(x, plot.Y), new(x, plot.Bottom), tick.Value == 0 ? theme.Axis : theme.Grid, 1);
            }
        }

        if (layout.IsHorizontal)
        {
            return;
        }

        foreach (var tick in layout.Vertical.Ticks)
        {
            var y = Crisp(layout.Y(tick.Value));
            canvas.Line(new(plot.X, y), new(plot.Right, y), tick.Value == 0 ? theme.Axis : theme.Grid, 1);
        }
    }

    /// <summary>Writes the text beside the axes.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    private static void Labels(IChartCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        canvas.Text(layout.VerticalTitle, layout.VerticalTitlePlace, theme.Muted, ChartFont.Small);
        foreach (var tick in layout.Vertical.Ticks)
        {
            var size = ChartFont.Measure(tick.Text, ChartFont.Small);
            canvas.Text(tick.Text, new(layout.LabelRight - size.Width, layout.Y(tick.Value) - (size.Height * Half)), theme.Muted, ChartFont.Small);
        }

        foreach (var tick in layout.Horizontal.Ticks)
        {
            var width = ChartFont.Measure(tick.Text, ChartFont.Small).Width;
            var right = Math.Max(0, layout.Frame.Size.Width - width - 1);
            canvas.Text(tick.Text, new(Math.Clamp(layout.X(tick.Value) - (width * Half), 0, right), layout.LabelTop), theme.Muted, ChartFont.Small);
        }

        var title = ChartFont.Measure(layout.HorizontalTitle, ChartFont.Small).Width;
        canvas.Text(layout.HorizontalTitle, new(layout.Plot.Center.X - (title * Half), layout.HorizontalTitleTop), theme.Muted, ChartFont.Small);
    }

    /// <summary>Moves a thin line to the middle of a pixel.</summary>
    /// <param name="place">Place.</param>
    /// <returns>A place that does not blur.</returns>
    private static double Crisp(double place) => Math.Round(place) + Half;
}
