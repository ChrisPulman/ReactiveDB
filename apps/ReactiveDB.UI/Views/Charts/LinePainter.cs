// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws lines, areas and dots.</summary>
internal static class LinePainter
{
    /// <summary>Thickness of a line.</summary>
    private const double Width = 2;

    /// <summary>Radius of a dot on a line.</summary>
    private const double Dot = 4;

    /// <summary>Space around a dot in the color of the surface.</summary>
    private const double Ring = 2;

    /// <summary>Space of a dot on a line. More dots would hide the line.</summary>
    private const double DotSpace = 18;

    /// <summary>Radius of a dot in a chart with many dots.</summary>
    private const double SmallDot = 2.5;

    /// <summary>Number of dots from which they are small and transparent.</summary>
    private const int ManyDots = 600;

    /// <summary>Opacity of one of many dots.</summary>
    private const double DotOpacity = 0.55;

    /// <summary>Opacity of an area.</summary>
    private const double AreaOpacity = 0.14;

    /// <summary>Opacity of an area in a stack.</summary>
    private const double StackOpacity = 0.6;

    /// <summary>Opacity of the band between the smallest and the largest value.</summary>
    private const double BandOpacity = 0.3;

    /// <summary>Draws one line for each series.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        for (var series = 0; series < layout.Model.Series.Length; series++)
        {
            foreach (var part in Parts(layout, series))
            {
                Fill(canvas, layout, (series, part), theme.Of(series));
            }
        }

        for (var series = 0; series < layout.Model.Series.Length; series++)
        {
            var hasDots = Visible(layout, layout.Model.Series[series]) * DotSpace < layout.Plot.Width;
            foreach (var part in Parts(layout, series))
            {
                canvas.Polyline(part.ConvertAll(static entry => entry.Place), theme.Of(series), Width);
                if (hasDots || part.Count == 1)
                {
                    part.ForEach(entry => Circle(canvas, entry.Place, theme.Of(series), theme.Surface));
                }
            }
        }
    }

    /// <summary>Draws one dot for each value.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="theme">Colors.</param>
    internal static void Dots(IChartCanvas canvas, ChartLayout layout, ChartTheme theme)
    {
        var count = 0;
        foreach (var series in layout.Model.Series)
        {
            count += series.Points.Length;
        }

        for (var index = 0; index < layout.Model.Series.Length; index++)
        {
            var color = theme.Of(index);
            foreach (var point in layout.Model.Series[index].Points)
            {
                var place = new Point(layout.X(point.X), layout.Y(point.Y));
                if (count > ManyDots)
                {
                    canvas.Circle(place, SmallDot, ChartTheme.Fade(color, DotOpacity));
                    continue;
                }

                Circle(canvas, place, color, theme.Surface);
            }
        }
    }

    /// <summary>Draws a dot that stays visible on top of others.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="place">Center.</param>
    /// <param name="color">Color of the dot.</param>
    /// <param name="surface">Color of the ring.</param>
    internal static void Circle(IChartCanvas canvas, Point place, Color color, Color surface)
    {
        canvas.Circle(place, Dot + Ring, surface);
        canvas.Circle(place, Dot, color);
    }

    /// <summary>Fills the space below a line, or between its smallest and largest values.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="line">Series and its connected marks.</param>
    /// <param name="color">Color of the series.</param>
    private static void Fill(IChartCanvas canvas, ChartLayout layout, (int Series, List<(Point Place, ChartPoint Value)> Marks) line, Color color)
    {
        var (series, part) = line;
        var outline = new List<Point>(part.Count + part.Count);
        if (layout.Model.IsCondensed)
        {
            part.ForEach(entry => outline.Add(new(entry.Place.X, layout.Y(entry.Value.High))));
            for (var index = part.Count - 1; index >= 0; index--)
            {
                outline.Add(new(part[index].Place.X, layout.Y(part[index].Value.Low)));
            }

            canvas.Polygon(outline, ChartTheme.Fade(color, BandOpacity));
            outline.Clear();
        }

        if (layout.Model.Settings.Kind is not ChartKind.Area)
        {
            return;
        }

        part.ForEach(entry => outline.Add(entry.Place));
        if (layout.Model.Settings.IsStacked)
        {
            for (var index = part.Count - 1; index >= 0; index--)
            {
                outline.Add(new(part[index].Place.X, layout.Y(ChartStack.Extent(layout.Model, series, index).From)));
            }
        }
        else
        {
            var zero = layout.Y(Math.Clamp(0, layout.Vertical.Axis.Minimum, layout.Vertical.Axis.Maximum));
            outline.Add(new(part[^1].Place.X, zero));
            outline.Add(new(part[0].Place.X, zero));
        }

        canvas.Polygon(outline, ChartTheme.Fade(color, layout.Model.Settings.IsStacked ? StackOpacity : AreaOpacity));
    }

    /// <summary>Counts the values in the visible part.</summary>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="series">Series.</param>
    /// <returns>Number of values.</returns>
    private static int Visible(ChartLayout layout, ChartSeries series)
    {
        var axis = layout.Horizontal.Axis;
        var count = 0;
        foreach (var point in series.Points)
        {
            count += point.X >= axis.Minimum && point.X <= axis.Maximum ? 1 : 0;
        }

        return count;
    }

    /// <summary>Divides a series at its missing values.</summary>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="series">Position of the series.</param>
    /// <returns>Parts with at least one value.</returns>
    private static List<List<(Point Place, ChartPoint Value)>> Parts(ChartLayout layout, int series)
    {
        var parts = new List<List<(Point Place, ChartPoint Value)>>();
        var isOpen = false;
        var isStacked = layout.Model.Settings.IsStacked;
        var points = layout.Model.Series[series].Points;
        for (var index = 0; index < points.Length; index++)
        {
            // A missing part of a stack counts as zero, because the parts above it need a place to stand on.
            var point = points[index];
            if (!point.IsFilled && !isStacked)
            {
                isOpen = false;
                continue;
            }

            if (!isOpen)
            {
                parts.Add([]);
                isOpen = true;
            }

            var value = isStacked ? ChartStack.Extent(layout.Model, series, index).To : point.Y;
            parts[^1].Add((new(layout.X(point.X), layout.Y(value)), point));
        }

        return parts;
    }
}
