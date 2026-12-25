// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Draws boxes with whiskers.</summary>
internal static class BoxPainter
{
    /// <summary>Thickness of the lines.</summary>
    private const double Width = 2;

    /// <summary>Opacity of a box.</summary>
    private const double Opacity = 0.35;

    /// <summary>Share of the box width on both sides of a whisker end.</summary>
    private const double Inset = 0.25;

    /// <summary>Radius of the corners.</summary>
    private const double Radius = 3;

    /// <summary>Draws the boxes.</summary>
    /// <param name="canvas">Destination.</param>
    /// <param name="layout">Arranged chart.</param>
    /// <param name="marks">Places of the marks.</param>
    /// <param name="theme">Colors.</param>
    internal static void Paint(IChartCanvas canvas, ChartLayout layout, ChartMarks marks, ChartTheme theme)
    {
        var color = theme.Of(0);
        for (var series = 0; series < layout.Model.Series.Length; series++)
        {
            var points = layout.Model.Series[series].Points;
            for (var index = 0; index < points.Length; index++)
            {
                var (area, point) = (marks.Area(new(series, index)), points[index]);
                var (upper, lower, middle) = (layout.Y(point.Upper), layout.Y(point.Lower), layout.Y(point.Y));
                var side = area.Width * Inset;
                canvas.Line(new(area.Center.X, area.Y), new(area.Center.X, upper), color, 1);
                canvas.Line(new(area.Center.X, lower), new(area.Center.X, area.Bottom), color, 1);
                canvas.Line(new(area.X + side, area.Y), new(area.Right - side, area.Y), color, 1);
                canvas.Line(new(area.X + side, area.Bottom), new(area.Right - side, area.Bottom), color, 1);
                canvas.Rectangle(new(area.X, upper, area.Width, Math.Max(1, lower - upper)), ChartTheme.Fade(color, Opacity), Radius);
                canvas.Line(new(area.X, middle), new(area.Right, middle), theme.Text, Width);
            }
        }
    }
}
